using System.Text.Json;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Common;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Scraping;

/// <summary>
/// What an account has scraped so far: its run history, its daily group-slot usage, its statistics and the jobs its
/// runs collected. Every read is limited to the caller's own runs, administrators included.
/// </summary>
public interface IScrapeHistoryService
{
    /// <summary>One page of the caller's runs, newest first, each with whether it can still be processed again.</summary>
    Task<RunHistoryResponse> RunsAsync(string ownerId, int page = 1, CancellationToken ct = default);

    /// <summary>
    /// The caller's scrape runs for the last <paramref name="days"/> Vietnam-time days, grouped by day, showing which
    /// runs used a daily Facebook group slot. Re-scraping a group on the same day does not use another slot.
    /// </summary>
    Task<UsageResponse> UsageAsync(string ownerId, int days, CancellationToken ct = default);

    /// <summary>
    /// Scrape statistics of the caller's runs in the last <paramref name="days"/> Vietnam-time days: totals, one row
    /// per day, and breakdowns by source, Facebook group, keyword and stop reason.
    /// </summary>
    Task<RunStatsResponse> RunStatsAsync(string ownerId, int days, CancellationToken ct = default);

    /// <summary>One page of the jobs the caller's runs collected, most recently seen first.</summary>
    Task<ScrapedJobsPage> MyScrapedJobsAsync(string ownerId, int page, string? platform, string? keyword, CancellationToken ct);
}

/// <inheritdoc cref="IScrapeHistoryService"/>
public sealed class ScrapeHistoryService(IScrapeRunRepository runs, IUserJobRepository userJobs) : IScrapeHistoryService
{
    /// <summary>Longest period (days) of the usage and statistics pages.</summary>
    private const int MaxReportDays = 90;

    public async Task<RunHistoryResponse> RunsAsync(string ownerId, int page = 1, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ScrapeAccessException("Thiếu danh tính người dùng.");
        page = ListPaging.Clamp(page);
        var retryCutoff = ScrapeRunService.RetryCutoff;
        // One extra row tells whether a next page exists.
        var runRows = await runs.HistoryPageAsync(ownerId, (page - 1) * ListPaging.PageSize, ListPaging.PageSize + 1, ct);
        var rows = runRows.Select(r =>
        {
            // The keyword and location live in the run's criteria JSON, as on the usage history.
            var (keyword, location) = ReadCriteria(r.CriteriaJson);
            return new RunHistoryItem
            {
                Id = r.Id, Platform = r.Platform, GroupName = r.GroupName, Keyword = keyword, Location = location,
                CreatedAt = r.CreatedAt, CompletedAt = r.CompletedAt,
                Status = r.Status, Message = r.Message, RequestedLimit = r.RequestedLimit,
                FetchedCount = r.FetchedCount, InsertedCount = r.InsertedCount,
                UpdatedCount = r.UpdatedCount, FailedCount = r.FailedCount,
                MatchedCount = r.InsertedCount + r.UpdatedCount + r.UnchangedCount, StopReason = r.StopReason,
                // The same rule as ScrapeRunService.StatusAsync and RetryAsync.
                CanRetry = r.HasRawData && r.CreatedAt >= retryCutoff && r.RetryCount < ScrapeRunService.MaxRetries
                    && r.Status is ScrapeRunStatus.Partial or ScrapeRunStatus.Failed
            };
        }).ToList();
        return new RunHistoryResponse(rows.Take(ListPaging.PageSize).ToArray(), page, rows.Count > ListPaging.PageSize);
    }

    public async Task<UsageResponse> UsageAsync(string ownerId, int days, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ScrapeAccessException("Thiếu danh tính người dùng.");
        days = Math.Clamp(days, 1, MaxReportDays);
        var today = VietnamTime.Day(DateTime.UtcNow);
        var since = VietnamTime.StartOfDayUtc(today.AddDays(-(days - 1)));
        // One account's runs over at most 90 days; the cap only guards against a runaway account.
        const int maxRuns = 1000;
        var reportRows = await runs.ReportRowsAsync(ownerId, since, maxRuns, ct);
        var slotsTaken = new HashSet<(DateOnly, Guid)>();
        var items = reportRows.Select(r =>
        {
            var day = VietnamTime.Day(r.CreatedAt);
            // The first run of a group on a day uses the slot; later runs of that group on that day share it.
            var usedSlot = r.FacebookGroupId is Guid groupId &&
                r.Platform == Platforms.Facebook &&
                slotsTaken.Add((day, groupId));
            var (keyword, location) = ReadCriteria(r.CriteriaJson);
            return (day, item: new UsageRunItem(r.Id, r.Platform, r.GroupName, keyword, location,
                r.CreatedAt, r.Status, r.RequestedLimit, r.FetchedCount, r.InsertedCount, r.UpdatedCount, usedSlot,
                r.InsertedCount + r.UpdatedCount + r.UnchangedCount, r.StopReason));
        }).ToList();
        var result = items.GroupBy(x => x.day).OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var list = g.Select(x => x.item).OrderByDescending(x => x.CreatedAt).ToArray();
                return new UsageDay(g.Key.ToString("yyyy-MM-dd"), list.Count(x => x.UsedGroupSlot),
                    list.Sum(x => x.InsertedCount), list.Sum(x => x.UpdatedCount), list);
            }).ToArray();
        return new UsageResponse(result);
    }

    public async Task<RunStatsResponse> RunStatsAsync(string ownerId, int days, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ScrapeAccessException("Thiếu danh tính người dùng.");
        days = Math.Clamp(days, 1, MaxReportDays);
        var today = VietnamTime.Day(DateTime.UtcNow);
        var first = today.AddDays(-(days - 1));
        var since = VietnamTime.StartOfDayUtc(first);
        // One account's runs over at most 90 days is a small set; the keyword lives in CriteriaJson, so group here.
        const int maxRuns = 5000;
        // Labels of the "stop reason" breakdown for runs that carry no reason of their own.
        const string runningReason = "running", unknownReason = "unknown";
        var reportRows = await runs.ReportRowsAsync(ownerId, since, maxRuns, ct);
        var rows = reportRows.Select(r =>
        {
            var running = ScrapeRunStatus.IsActive(r.Status);
            var matched = r.InsertedCount + r.UpdatedCount + r.UnchangedCount;
            var reason = r.StopReason
                ?? (r.Status == ScrapeRunStatus.Failed ? StopReasons.Failed : running ? runningReason : unknownReason);
            return (Day: VietnamTime.Day(r.CreatedAt), Source: r.Platform, r.GroupName,
                Keyword: ReadCriteria(r.CriteriaJson).Keyword, Running: running, Failed: r.Status == ScrapeRunStatus.Failed,
                r.RequestedLimit, New: r.InsertedCount, Updated: r.UpdatedCount, Matched: matched, Reason: reason);
        }).ToList();
        var finished = rows.Where(r => !r.Running && r.RequestedLimit > 0).ToList();
        var totals = new RunStatsTotals(rows.Count, rows.Sum(r => r.New), rows.Sum(r => r.Updated), rows.Sum(r => r.Matched),
            finished.Sum(r => r.RequestedLimit), finished.Sum(r => Math.Min(r.Matched, r.RequestedLimit)),
            rows.Count(r => r.Reason == StopReasons.TargetReached), rows.Count(r => r.Failed), rows.Count(r => r.Running));
        var byDay = rows.GroupBy(r => r.Day).ToDictionary(g => g.Key, g => g.ToList());
        var daily = Enumerable.Range(0, days).Select(i => first.AddDays(i)).Select(day =>
        {
            var list = byDay.GetValueOrDefault(day) ?? [];
            return new RunStatsDay(day.ToString("yyyy-MM-dd"), list.Count, list.Sum(r => r.New), list.Sum(r => r.Updated),
                list.Sum(r => r.Matched));
        }).ToArray();
        static RunStatsCount[] Buckets<T>(IEnumerable<T> items, Func<T, string?> name, Func<T, int> added, int take) =>
            items.Select(item => (Name: name(item)?.Trim(), New: added(item)))
                .Where(x => !string.IsNullOrEmpty(x.Name))
                .GroupBy(x => x.Name!, StringComparer.OrdinalIgnoreCase)
                .Select(g => new RunStatsCount(g.First().Name!, g.Count(), g.Sum(x => x.New)))
                .OrderByDescending(x => x.Runs).ThenByDescending(x => x.NewJobs).ThenBy(x => x.Name).Take(take).ToArray();
        return new RunStatsResponse(days, totals, daily,
            Buckets(rows, r => r.Source, r => r.New, 10),
            Buckets(rows.Where(r => r.Source == Platforms.Facebook), r => r.GroupName, r => r.New, 5),
            Buckets(rows, r => r.Keyword, r => r.New, 5),
            Buckets(rows, r => r.Reason, r => r.New, 10));
    }

    public async Task<ScrapedJobsPage> MyScrapedJobsAsync(string ownerId, int page, string? platform,
        string? keyword, CancellationToken ct)
    {
        const int pageSize = ListPaging.PageSize;
        page = ListPaging.Clamp(page);
        var source = string.IsNullOrWhiteSpace(platform) ? null : platform.Trim().ToLowerInvariant();
        var term = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim().ToLowerInvariant();
        var rows = await userJobs.ScrapedJobsPageAsync(ownerId, source, term, (page - 1) * pageSize, pageSize + 1, ct);
        return new ScrapedJobsPage(rows.Take(pageSize).ToArray(), page, rows.Count > pageSize);
    }

    /// <summary>Reads the search keyword and location a run was started with. Unknown shapes give nulls.</summary>
    private static (string? Keyword, string? Location) ReadCriteria(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return (null, null);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, null);
            string? Read(params string[] names)
            {
                foreach (var property in doc.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String &&
                        names.Contains(property.Name, StringComparer.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(property.Value.GetString()))
                        return property.Value.GetString()!.Trim();
                }
                return null;
            }
            return (Read("FacebookSearchKeyword", "Keyword"), Read("Location"));
        }
        catch (JsonException) { return (null, null); }
    }
}
