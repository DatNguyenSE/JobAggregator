using JobAggregator.BusinessLogic.Services.Scraping;
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Mappings;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.BusinessLogic.Services.Matching;
using JobAggregator.BusinessLogic.Services.Scrapers;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using JobAggregator.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.BusinessLogic.Services;

public sealed class JobCatalogService(AppDbContext db, IAmazonSQS sqs, IServiceProvider? serviceProvider,
    IStaleRunSweepSchedule? sweepSchedule = null)
{
    private readonly JobUserStatusService statuses = new(db);
    /// <summary>
    /// A run still pending, scraping or processing this long after it started is closed as failed when its owner
    /// starts another. It must exceed the slowest healthy run: the fetch step (5 minutes at most) followed by the
    /// processing step (15 minute function limit).
    /// </summary>
    public const int StaleRunMinutes = 20;

    /// <summary>
    /// Raw scrape data (<c>raw-jobs/</c> in RawDataBucket) is deleted this many days after upload by the bucket's
    /// lifecycle rule in template.yaml. An older run can no longer be processed again, so it is not offered a retry.
    /// </summary>
    public const int RawDataRetentionDays = 30;

    private static DateTime RetryCutoff => DateTime.UtcNow.AddDays(-RawDataRetentionDays);

    /// <summary>
    /// Fails runs still pending, scraping or processing <see cref="StaleRunMinutes"/> after they started: a function that
    /// crashed or timed out never closes its run. Every owner's runs (<paramref name="ownerId"/> null) when a new run starts
    /// and from the sweep; one owner's runs otherwise. Returns how many runs were closed.
    /// </summary>
    public Task<int> CloseStaleRunsAsync(string? ownerId, DateTime now) =>
        db.ScrapeRuns.Where(r => (ownerId == null || r.OwnerId == ownerId)
                && (r.Status == ScrapeRunStatus.Pending || r.Status == ScrapeRunStatus.Scraping || r.Status == ScrapeRunStatus.Processing)
                && (r.StartedAt ?? r.CreatedAt) < now.AddMinutes(-StaleRunMinutes))
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, ScrapeRunStatus.Failed)
                .SetProperty(r => r.CompletedAt, now)
                .SetProperty(r => r.Message, "Lượt hết thời gian. Kiểm tra dữ liệu gốc hoặc Apify trước khi cào lại."));

    /// <summary>Moves the shared stale-run sweep to an hour from now. A failure is logged; it never fails the run.</summary>
    private async Task PushBackSweepAsync()
    {
        if (sweepSchedule is null) return;
        try { await sweepSchedule.PushBackAsync(DateTime.UtcNow); }
        catch (Exception error) { Console.WriteLine($"[SweepScheduleFailed] {error.GetType().Name}: {error.Message}"); }
    }

    /// <summary>Whether a run is still pending, scraping or processing; the sweep then moves its schedule again.</summary>
    public Task<bool> HasActiveRunsAsync() => db.ScrapeRuns.AnyAsync(r =>
        r.Status == ScrapeRunStatus.Pending || r.Status == ScrapeRunStatus.Scraping || r.Status == ScrapeRunStatus.Processing);

    public async Task<ScrapedJobsPage> MyScrapedJobsAsync(string ownerId, int page, string? platform,
        string? keyword, CancellationToken ct)
    {
        const int pageSize = 20;
        page = Math.Clamp(page, 1, 10000);
        var query = from link in db.UserScrapedJobs.AsNoTracking()
                    join user in db.AppUsers on link.AppUserId equals user.Id
                    join job in db.JobPosts on link.JobPostId equals job.Id
                    where user.CognitoSub == ownerId
                    select new { link, job };

        if (!string.IsNullOrWhiteSpace(platform))
        {
            var source = platform.Trim().ToLowerInvariant();
            query = query.Where(row => row.job.Platform.ToLower() == source);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLowerInvariant();
            query = query.Where(row => row.job.Title.ToLower().Contains(term) ||
                (row.job.EmployerName ?? "").ToLower().Contains(term) ||
                (row.job.FacebookGroup != null && row.job.FacebookGroup.Name.ToLower().Contains(term)));
        }

        var rows = await query.OrderByDescending(row => row.link.LastSeenAt)
            .ThenByDescending(row => row.link.JobPostId)
            .Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(row => new ScrapedJobItem(row.job.Id, row.job.Title, row.job.Platform.ToLower(),
                row.job.FacebookGroup == null ? null : row.job.FacebookGroup.Name,
                row.job.EmployerName, row.job.Location, row.job.SalaryInfo, row.job.SourceUrl,
                row.link.FirstSeenAt, row.link.LastSeenAt, row.job.EmployerLogoUrl))
            .ToListAsync(ct);

        return new ScrapedJobsPage(rows.Take(pageSize).ToArray(), page, rows.Count > pageSize);
    }

    /// <summary>
    /// The caller's scrape runs for the last <paramref name="days"/> Vietnam-time days, grouped by day, showing which
    /// runs used a daily Facebook group slot. Re-scraping a group on the same day does not use another slot.
    /// </summary>
    public async Task<UsageResponse> UsageAsync(string ownerId, int days, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ScrapeAccessException("Thiếu danh tính người dùng.");
        days = Math.Clamp(days, 1, 90);
        var offset = TimeSpan.FromHours(7); // Vietnam has no daylight saving.
        var today = DateOnly.FromDateTime(DateTime.UtcNow + offset);
        var since = DateTime.SpecifyKind(today.AddDays(-(days - 1)).ToDateTime(TimeOnly.MinValue) - offset, DateTimeKind.Utc);
        var runs = await db.ScrapeRuns.AsNoTracking()
            .Where(r => r.OwnerId == ownerId && r.CreatedAt >= since)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Take(1000)
            .Select(r => new
            {
                r.Id, r.Platform, r.FacebookGroupId,
                GroupName = r.FacebookGroup == null ? null : r.FacebookGroup.Name,
                r.CriteriaJson, r.CreatedAt, r.Status, r.RequestedLimit, r.FetchedCount, r.InsertedCount, r.UpdatedCount,
                r.UnchangedCount, r.StopReason
            }).ToListAsync(ct);
        var slotsTaken = new HashSet<(DateOnly, Guid)>();
        var items = runs.Select(r =>
        {
            var day = DateOnly.FromDateTime(r.CreatedAt + offset);
            var usedSlot = r.FacebookGroupId is Guid groupId &&
                string.Equals(r.Platform, "facebook", StringComparison.OrdinalIgnoreCase) &&
                slotsTaken.Add((day, groupId));
            var (keyword, location) = ReadCriteria(r.CriteriaJson);
            return (day, item: new UsageRunItem(r.Id, r.Platform.ToLowerInvariant(), r.GroupName, keyword, location,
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

    /// <summary>
    /// Scrape statistics of the caller's runs in the last <paramref name="days"/> Vietnam-time days: totals, one row
    /// per day, and breakdowns by source, Facebook group, keyword and stop reason. Owner-scoped, admins included.
    /// </summary>
    public async Task<RunStatsResponse> RunStatsAsync(string ownerId, int days, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ScrapeAccessException("Thiếu danh tính người dùng.");
        days = Math.Clamp(days, 1, 90);
        var offset = TimeSpan.FromHours(7); // Vietnam has no daylight saving.
        var today = DateOnly.FromDateTime(DateTime.UtcNow + offset);
        var first = today.AddDays(-(days - 1));
        var since = DateTime.SpecifyKind(first.ToDateTime(TimeOnly.MinValue) - offset, DateTimeKind.Utc);
        // One account's runs over at most 90 days is a small set; the keyword lives in CriteriaJson, so group here.
        var runs = await db.ScrapeRuns.AsNoTracking()
            .Where(r => r.OwnerId == ownerId && r.CreatedAt >= since)
            .OrderBy(r => r.CreatedAt).Take(5000)
            .Select(r => new
            {
                r.Platform, GroupName = r.FacebookGroup == null ? null : r.FacebookGroup.Name, r.CriteriaJson,
                r.CreatedAt, r.Status, r.RequestedLimit, r.InsertedCount, r.UpdatedCount, r.UnchangedCount, r.StopReason
            }).ToListAsync(ct);
        var rows = runs.Select(r =>
        {
            var running = r.Status is ScrapeRunStatus.Pending or ScrapeRunStatus.Scraping or ScrapeRunStatus.Processing;
            var matched = r.InsertedCount + r.UpdatedCount + r.UnchangedCount;
            var reason = r.StopReason ?? (r.Status == ScrapeRunStatus.Failed ? "failed" : running ? "running" : "unknown");
            return (Day: DateOnly.FromDateTime(r.CreatedAt + offset), Source: r.Platform.ToLowerInvariant(), r.GroupName,
                Keyword: ReadCriteria(r.CriteriaJson).Keyword, Running: running, Failed: r.Status == ScrapeRunStatus.Failed,
                r.RequestedLimit, New: r.InsertedCount, Updated: r.UpdatedCount, Matched: matched, Reason: reason);
        }).ToList();
        var finished = rows.Where(r => !r.Running && r.RequestedLimit > 0).ToList();
        var totals = new RunStatsTotals(rows.Count, rows.Sum(r => r.New), rows.Sum(r => r.Updated), rows.Sum(r => r.Matched),
            finished.Sum(r => r.RequestedLimit), finished.Sum(r => Math.Min(r.Matched, r.RequestedLimit)),
            rows.Count(r => r.Reason == "target_reached"), rows.Count(r => r.Failed), rows.Count(r => r.Running));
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
            Buckets(rows.Where(r => r.Source == "facebook"), r => r.GroupName, r => r.New, 5),
            Buckets(rows, r => r.Keyword, r => r.New, 5),
            Buckets(rows, r => r.Reason, r => r.New, 10));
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
    public async Task<RunHistoryResponse> HistoryAsync(string ownerId, int page = 1, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ScrapeAccessException("Thiếu danh tính người dùng.");
        page = Math.Clamp(page, 1, 10000);
        var retryCutoff = RetryCutoff;
        // Personal history is always owner-scoped, including administrators.
        var rows = await db.ScrapeRuns.AsNoTracking()
            .Where(r => r.OwnerId == ownerId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * 20).Take(21)
            .Select(r => new RunHistoryItem {
                Id = r.Id, Platform = r.Platform,
                GroupName = r.FacebookGroup == null ? null : r.FacebookGroup.Name, CriteriaJson = r.CriteriaJson,
                CreatedAt = r.CreatedAt, CompletedAt = r.CompletedAt,
                Status = r.Status, Message = r.Message, RequestedLimit = r.RequestedLimit,
                FetchedCount = r.FetchedCount, InsertedCount = r.InsertedCount,
                UpdatedCount = r.UpdatedCount, FailedCount = r.FailedCount,
                MatchedCount = r.InsertedCount + r.UpdatedCount + r.UnchangedCount, StopReason = r.StopReason,
                CanRetry = r.RawDataKey != null && r.CreatedAt >= retryCutoff
                    && (r.Status == ScrapeRunStatus.Partial || r.Status == ScrapeRunStatus.Failed)
            }).ToListAsync(ct);
        // The keyword and location live in the run's criteria JSON, as on the usage history.
        foreach (var row in rows)
        {
            (row.Keyword, row.Location) = ReadCriteria(row.CriteriaJson);
            row.CriteriaJson = null;
        }
        return new RunHistoryResponse(rows.Take(20).ToArray(), page, rows.Count > 20);
    }

    public async Task<object> GroupsAsync(int page = 1, string? province = null)
    {
        page = Math.Clamp(page, 1, 10000);
        province = string.IsNullOrWhiteSpace(province) ? null : province.Trim();
        var provinces = await db.FacebookGroups.AsNoTracking().Where(g => g.Province != null)
            .Select(g => g.Province!).Distinct().OrderBy(p => p).ToListAsync();
        var groupQuery = db.FacebookGroups.AsNoTracking()
            .Where(g => province == null || (province == "__none__" ? g.Province == null : g.Province == province));
        var rows = await groupQuery.OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Skip((page - 1) * 20).Take(21).Select(g => new {
                g.Id, g.Name, g.CanonicalUrl, g.Province, g.LastSuccessfulScrapedAt,
                JobCount = db.JobPosts.Count(j => j.FacebookGroupId == g.Id),
                LastFetchedCount = db.ScrapeRuns.Where(r => r.FacebookGroupId == g.Id && r.Status == ScrapeRunStatus.Complete)
                    .OrderByDescending(r => r.CompletedAt).Select(r => (int?)r.FetchedCount).FirstOrDefault()
            }).ToListAsync();
        return new { Groups = rows.Take(20), Page = page, HasMore = rows.Count > 20, Provinces = provinces };
    }

    /// <summary>
    /// Stored-job search. With <paramref name="ownerSub"/>, each job carries the caller's own mark and
    /// <see cref="SearchCriteriaDto.UserStatuses"/> can filter by it.
    /// </summary>
    public async Task<JobSearchResponse> ReadAsync(SearchCriteriaDto criteria, string? ownerSub = null)
    {
        var source = ReadSource(criteria);
        var wantedStatuses = JobUserStatusService.NormalizeFilter(criteria.UserStatuses);
        var page = Math.Clamp(criteria.Page, 1, 10000);
        var size = Math.Clamp(criteria.PageSize, 1, 50);
        // An unknown label is kept as typed so it matches nothing, rather than silently dropping the filter.
        var occupation = string.IsNullOrWhiteSpace(criteria.Occupation) ? null
            : OccupationCatalog.Canonicalize(criteria.Occupation) ?? criteria.Occupation.Trim();
        var extraFilters = new List<System.Linq.Expressions.Expression<Func<JobPost, bool>>>();
        if (criteria.ExperienceLevels is { Length: > 0 }) extraFilters.Add(ExperienceLevels.Predicate(criteria.ExperienceLevels));
        if (criteria.SeniorityLevels is { Length: > 0 }) extraFilters.Add(SeniorityLevels.Predicate(criteria.SeniorityLevels));
        // Profile filter. Occupations and skills run in SQL; shifts and salary are free text, so they run below.
        var wantedOccupations = (criteria.Occupations ?? [])
            .Select(label => OccupationCatalog.Canonicalize(label) ?? (label ?? "").Trim())
            .Where(label => label != "").Distinct().ToArray();
        if (wantedOccupations.Length > 0) extraFilters.Add(OccupationMatch.Predicate(wantedOccupations));
        var skillPhrases = SkillPhrases.Normalize(criteria.Skills);
        if (skillPhrases.Length > 0) extraFilters.Add(SkillPhrases.Predicate(skillPhrases));
        // The caller's own marks run in SQL too, before paging, so pages stay full.
        if (wantedStatuses.Length > 0)
            extraFilters.Add(statuses.Predicate(await statuses.AccountIdAsync(ownerSub), wantedStatuses));
        // "all" reads both platforms at once. Facebook posts are matched by title/roles (FacebookJobKeyword),
        // Vieclam24h jobs by the wider keyword rule, so with a keyword each platform uses its own rule.
        var keyword = criteria.Keyword ?? "";
        var all = source == "all";
        if (all && keyword.Trim() != "")
        {
            var key = keyword.Trim().ToLowerInvariant();
            System.Linq.Expressions.Expression<Func<JobPost, bool>> isFacebook = j => j.Platform.ToLower() == "facebook";
            System.Linq.Expressions.Expression<Func<JobPost, bool>> notFacebook = j => j.Platform.ToLower() != "facebook";
            System.Linq.Expressions.Expression<Func<JobPost, bool>> wide = j => j.Title.ToLower().Contains(key)
                || j.Roles.Any(role => role.ToLower().Contains(key))
                || (j.EmployerName ?? "").ToLower().Contains(key)
                || j.Occupations.Any(label => label.ToLower().Contains(key)) || j.SearchKeyword.Keyword.ToLower() == key;
            extraFilters.Add(PredicateBuilder.AnyOf<JobPost>([
                PredicateBuilder.AllOf(isFacebook, FacebookJobKeyword.Build(keyword)),
                PredicateBuilder.AllOf(notFacebook, wide)]));
        }
        var platforms = all ? new[] { "facebook", "vieclam24h" } : new[] { source };
        var query = JobSearchQuery.Apply(db.JobPosts.AsNoTracking(), source == "vieclam24h" ? keyword : "", criteria.Location ?? "",
            criteria.JobType ?? "", null, platforms, occupation, criteria.IncludeExpired ? null : DateTime.UtcNow,
            extraFilters.Count > 0 ? extraFilters : null);
        if (source == "facebook")
        {
            // No group chosen = every group.
            if (criteria.FacebookGroupId.HasValue)
                query = query.Where(j => j.FacebookGroupId == criteria.FacebookGroupId);
            query = query.Where(FacebookJobKeyword.Build(keyword));
        }
        else if (all && criteria.FacebookGroupId.HasValue)
        {
            // A group only narrows Facebook posts; Vieclam24h jobs stay.
            query = query.Where(j => j.FacebookGroupId == criteria.FacebookGroupId || j.Platform.ToLower() != "facebook");
        }        var wantedShifts = ShiftMatcher.Normalize(criteria.Shifts);
        var salaryWanted = SalaryMatcher.IsWanted(criteria.SalaryMinVnd, criteria.SalaryMaxVnd);
        var rows = wantedShifts.Length == 0 && !salaryWanted
            ? await query.Include(j => j.Locations).OrderByDescending(j => j.PostedDate).ThenBy(j => j.Id)
                .Skip((page - 1) * size).Take(size + 1).ToListAsync()
            : await ReadWithTextFiltersAsync(query, page, size, wantedShifts, criteria);
        var jobs = rows.Take(size).Select(j => j.ToDto()).ToList();
        await statuses.AttachAsync(ownerSub, jobs);
        return new JobSearchResponse { Jobs = jobs,
            RequestedCount = size, Page = page, HasMore = rows.Count > size, FacebookGroupId = criteria.FacebookGroupId };
    }

    // Shifts and salary are read from free text, which SQL cannot do. So the newest matching rows (a bounded
    // number) are checked here, and only the requested page is loaded in full.
    private const int TextFilterScanLimit = 2000;

    private async Task<List<JobPost>> ReadWithTextFiltersAsync(IQueryable<JobPost> query, int page, int size,
        string[] wantedShifts, SearchCriteriaDto criteria)
    {
        var facts = await query.OrderByDescending(j => j.PostedDate).ThenBy(j => j.Id)
            .Select(j => new { j.Id, j.SalaryInfo, j.WorkingHours, j.WorkingDays })
            .Take(TextFilterScanLimit).ToListAsync();
        var period = criteria.SalaryPeriod?.Trim().ToLowerInvariant();
        var pageIds = facts
            .Where(f => ShiftMatcher.Matches(f.WorkingHours, f.WorkingDays, wantedShifts)
                && SalaryMatcher.Matches(f.SalaryInfo, criteria.SalaryMinVnd, criteria.SalaryMaxVnd, period))
            .Select(f => f.Id).Skip((page - 1) * size).Take(size + 1).ToList();
        if (pageIds.Count == 0) return [];
        var loaded = (await db.JobPosts.AsNoTracking().Include(j => j.Locations)
            .Where(j => pageIds.Contains(j.Id)).ToListAsync()).ToDictionary(j => j.Id);
        return pageIds.Where(loaded.ContainsKey).Select(id => loaded[id]).ToList();
    }

    /// <summary>The most common occupation labels among a source's stored jobs, for the Home filter chips.</summary>
    public async Task<IReadOnlyList<OccupationCount>> TopOccupationsAsync(string source, int take, bool includeExpired,
        CancellationToken ct = default)
    {
        var platform = (source ?? "").Trim().ToLowerInvariant();
        if (platform is not ("facebook" or "vieclam24h" or "all"))
            throw new ArgumentException("Chọn nguồn Facebook, Vieclam24h hoặc tất cả.");
        take = Math.Clamp(take, 1, 60);
        var now = DateTime.UtcNow;
        // EF Core 8 cannot translate SelectMany over a text[] column, so unnest it in SQL.
        var rows = await db.Database.SqlQuery<OccupationRow>($"""
            SELECT label AS "Name", COUNT(*)::integer AS "Count"
            FROM "JobPosts" AS j CROSS JOIN LATERAL unnest(j."Occupations") AS label
            WHERE ({platform} = 'all' OR lower(j."Platform") = {platform})
              AND ({includeExpired} OR j."ExpiresAt" IS NULL OR j."ExpiresAt" >= {now})
            GROUP BY label
            ORDER BY COUNT(*) DESC, label
            LIMIT {take}
            """).ToListAsync(ct);
        return rows.Select(row => new OccupationCount(row.Name, row.Count)).ToArray();
    }

    private sealed class OccupationRow
    {
        public string Name { get; set; } = "";
        public int Count { get; set; }
    }

    /// <summary>Stored-job reads accept one platform, or both (or none) meaning "all".</summary>
    private static string ReadSource(SearchCriteriaDto criteria)
    {
        var sources = (criteria.Sources ?? Array.Empty<string>()).Select(s => s.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (sources.Any(s => s != "facebook" && s != "vieclam24h"))
            throw new ArgumentException("Nguồn việc làm không hợp lệ.");
        return sources.Length == 1 ? sources[0] : "all";
    }

    public static string Source(SearchCriteriaDto criteria)
    {
        var sources = (criteria.Sources ?? Array.Empty<string>()).Select(s => s.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (sources.Length != 1 || (sources[0] != "facebook" && sources[0] != "vieclam24h"))
            throw new ArgumentException("Chọn đúng một nguồn Facebook hoặc Vieclam24h.");
        return sources[0];
    }

    private static string[] NormalizeLevels(string[]? values, Func<string?, string?> normalize, string label)
    {
        var result = new List<string>();
        foreach (var value in values ?? [])
        {
            var canonical = normalize(value) ?? throw new ArgumentException($"Mức {label} không hợp lệ: {value}.");
            if (!result.Contains(canonical)) result.Add(canonical);
        }
        return result.ToArray();
    }

    public async Task<JobSearchResponse> StartAsync(SearchCriteriaDto criteria, string idempotencyKey, string ownerId, bool isAdmin)
    {
        if (!Guid.TryParse(idempotencyKey, out _)) throw new ArgumentException("Thiếu mã chống gửi lặp hợp lệ.");
        var source = Source(criteria);
        criteria.Keyword = (criteria.Keyword ?? "").Trim();
        if (source == "vieclam24h" && criteria.Keyword.Length == 0) throw new ArgumentException("Nhập từ khóa việc làm.");
        var cap = int.TryParse(Environment.GetEnvironmentVariable("SCRAPE_MAX_POSTS"), out var max) ? Math.Clamp(max, 1, 500) : 500;
        if (criteria.MaxJobs < 1 || criteria.MaxJobs > cap) throw new ArgumentException($"Giới hạn hiện tại: 1–{cap} bài/lượt.");
        criteria.Page = 1;
        criteria.ExcludedExternalIds = Array.Empty<string>();
        criteria.Location = string.IsNullOrWhiteSpace(criteria.Province) ? (criteria.Location ?? "").Trim()
            : string.IsNullOrWhiteSpace(criteria.District) ? criteria.Province.Trim() : $"{criteria.District.Trim()}, {criteria.Province.Trim()}";
        criteria.JobType = (criteria.JobType ?? "").Trim();
        criteria.Sources = new[] { source };
        criteria.ExperienceLevels = NormalizeLevels(criteria.ExperienceLevels, ExperienceLevels.Normalize, "kinh nghiệm");
        criteria.SeniorityLevels = NormalizeLevels(criteria.SeniorityLevels, SeniorityLevels.Normalize, "cấp bậc");
        FacebookScrapeInput? facebookInput = null;
        if (source == "facebook")
        {
            var keywordMode = !string.IsNullOrWhiteSpace(criteria.FacebookSearchKeyword);
            DateTime? freshnessCutoff = null;
            if (keywordMode)
            {
                criteria.FacebookViewOption = null;
                criteria.FacebookFreshnessDays = null;
                criteria.FacebookOnlyPostsNewerThan = null;
            }
            else
            {
                var order = string.IsNullOrWhiteSpace(criteria.FacebookViewOption) ? FreshnessPolicy.ChronologicalOrder : criteria.FacebookViewOption;
                if (!new[] { "CHRONOLOGICAL", "RECENT_ACTIVITY", "TOP_POSTS", "CHRONOLOGICAL_LISTINGS" }.Contains(order))
                    throw new ArgumentException("Thứ tự sắp xếp bài Facebook không hợp lệ.");
                criteria.FacebookViewOption = order;
                if (order == FreshnessPolicy.ChronologicalOrder)
                {
                    if (!FreshnessPolicy.IsValidDays(criteria.FacebookFreshnessDays))
                        throw new ArgumentException("Số ngày phải từ 1 đến 90.");
                    freshnessCutoff = FreshnessPolicy.CutoffFor(true, order, criteria.FacebookFreshnessDays, DateTime.UtcNow);
                    criteria.FacebookFreshnessDays ??= FreshnessPolicy.DefaultDays;
                    criteria.FacebookOnlyPostsNewerThan = freshnessCutoff!.Value.ToString("yyyy-MM-dd");
                }
                else
                {
                    criteria.FacebookFreshnessDays = null;
                    criteria.FacebookOnlyPostsNewerThan = null;
                }
            }
            var maxPostAgeDays = await db.CatalogSettings.AsNoTracking().Select(s => (int?)s.MaxPostAgeDays).FirstOrDefaultAsync()
                ?? CatalogSettings.DefaultMaxPostAgeDaysValue;
            facebookInput = FacebookScrapeInput.From(criteria) with
            {
                FreshnessCutoff = freshnessCutoff,
                MaxAgeCutoff = FreshnessPolicy.MaxAgeCutoffFor(DateTime.UtcNow, maxPostAgeDays),
                ReadCap = ReadCap.For(criteria.MaxJobs, ReadCap.MultiplierFromEnvironment())
            };
        }

        var queue = Environment.GetEnvironmentVariable("SCRAPING_QUEUE_URL");
        var queued = !string.IsNullOrWhiteSpace(queue);
        if(string.IsNullOrWhiteSpace(queue) && serviceProvider == null)
            throw new InvalidOperationException("Dịch vụ cào chưa được cấu hình.");

        // Serialize admin scheduling across API instances; quota checks and insert are atomic.
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(763412901)");
        if (await db.AccountIdentities.AnyAsync(i => i.CognitoSub == ownerId))
            throw new ScrapeAccessException("Tài khoản vừa được liên kết. Hãy tải lại trang trước khi tiếp tục.");
        var previous = await db.ScrapeRuns.AsNoTracking().FirstOrDefaultAsync(r => r.OwnerId == ownerId && r.IdempotencyKey == idempotencyKey);
        if (previous != null) { await tx.CommitAsync(); return await StatusAsync(previous.Id,ownerId,isAdmin) ?? throw new InvalidOperationException(); }
        var now = DateTime.UtcNow;
        AppUser? requester = null;
        PlanPolicy? policy = null;
        if (!isAdmin)
        {
            requester = await db.AppUsers.SingleOrDefaultAsync(u => u.CognitoSub == ownerId);
            if(requester == null || requester.Status != AppUserStatus.Active) throw new ScrapeAccessException("Tài khoản không hợp lệ.");
            var subscription = await db.UserSubscriptions.AsNoTracking().SingleOrDefaultAsync(x=>x.AppUserId==requester.Id);
            policy = await db.PlanPolicies.AsNoTracking().SingleAsync(x=>x.Code=="Pro");
            if(!ProAccess.Active(subscription,now) || !policy.ScrapingEnabled) throw new ScrapeAccessException("Bạn cần gói Pro còn hiệu lực để cào dữ liệu.");
            if(criteria.MaxJobs > policy.PostsPerRun) throw new ScrapeAccessException($"Pro được cào tối đa {policy.PostsPerRun} bài/lượt.");
        }

        // Expire abandoned paid runs instead of holding the test UI forever. Never auto-recrawl. Every owner's runs: each
        // new run moves the shared sweep an hour later (StaleRunSweepSchedule), so a busy hour must not keep stuck runs open.
        await CloseStaleRunsAsync(null, now);
        if (await db.ScrapeRuns.AnyAsync(r => r.OwnerId == ownerId && (r.Status == ScrapeRunStatus.Pending || r.Status == ScrapeRunStatus.Scraping || r.Status == ScrapeRunStatus.Processing)))
            throw new InvalidOperationException("Đang có lượt cào/xử lý. Chờ lượt hiện tại kết thúc trước khi cào tiếp.");
        string scope;
        if (source == "facebook")
        {
            FacebookGroup? group = null;
            if (criteria.FacebookGroupId.HasValue)
                group = await db.FacebookGroups.FindAsync(criteria.FacebookGroupId.Value)
                    ?? throw new ArgumentException("Nhóm không tồn tại.");
            if (group == null && string.IsNullOrWhiteSpace(criteria.FacebookGroupUrl)) throw new ArgumentException("Nhập URL nhóm Facebook.");
            var url = FacebookGroupScraper.NormalizeGroupUrl(group?.CanonicalUrl ?? criteria.FacebookGroupUrl);
            criteria.FacebookGroupUrl = url;
            _ = FacebookGroupScraper.BuildInput(facebookInput! with { FacebookGroupUrl = url }, criteria.MaxJobs);
            var externalId = new Uri(url).Segments.Last().Trim('/');
            group ??= await db.FacebookGroups.FirstOrDefaultAsync(g => g.CanonicalUrl == url || (g.ExternalGroupId != null && g.ExternalGroupId == externalId));
            if (group == null)
            {
                var slug = new Uri(url).Segments.Last().Trim('/');
                group = new FacebookGroup { Id = Guid.NewGuid(), Name = slug, CanonicalUrl = url,
                    ExternalGroupId = slug.All(char.IsDigit) ? slug : null, CreatedAt = now };
                db.FacebookGroups.Add(group);
            }
            if (GroupNameResolver.NeedsName(group.Name, group.ExternalGroupId))
            {
                var resolved = await GroupNameResolver.ResolveAsync(group.CanonicalUrl);
                if (resolved != null) group.Name = resolved;
            }
            group.Province ??= GroupProvinceInference.Infer(group.Name);
            criteria.FacebookGroupId = group.Id;
            scope = "facebook:" + group.Id;
        }
        else
        {
            criteria.FacebookGroupId = null;
            scope = "vieclam24h:" + criteria.Keyword.ToLowerInvariant() + ":" + criteria.Location.ToLowerInvariant() + ":" + criteria.JobType.ToLowerInvariant();
        }
        if(source == "facebook" && requester != null && policy != null)
        {
            var day=ProAccess.Day(now);
            var groupId=criteria.FacebookGroupId!.Value;
            var used=db.FacebookGroupDailyUsages.Where(x=>x.AppUserId==requester.Id && x.UsageDay==day);
            var already=await used.AnyAsync(x=>x.FacebookGroupId==groupId);
            if(!ProAccess.WithinGroups(already,await used.CountAsync(),policy.FacebookGroupLimit))
                throw new ScrapeAccessException($"Đã dùng đủ {policy.FacebookGroupLimit} nhóm hôm nay. Hạn mức reset lúc 00:00 giờ Việt Nam.");
            if(!already) db.FacebookGroupDailyUsages.Add(new FacebookGroupDailyUsage {AppUserId=requester.Id,FacebookGroupId=groupId,UsageDay=day,CreatedAt=now});
        }
        criteria.RequestId = Guid.NewGuid();
        var run = new ScrapeRun { Id = criteria.RequestId.Value, Platform = source, FacebookGroupId = criteria.FacebookGroupId,
            OwnerId = ownerId, ScopeKey = scope, IdempotencyKey = idempotencyKey, CreatedAt = now,
            // With a queue the fetch step has no database, so this run is marked scraping here. Local runs keep the
            // pending state that the in-process fetcher claims.
            Status = queued ? ScrapeRunStatus.Scraping : ScrapeRunStatus.Pending, StartedAt = queued ? now : null,
            RequestedLimit = criteria.MaxJobs,
            CriteriaJson = source == "facebook"
                ? JsonSerializer.Serialize(facebookInput! with { FacebookGroupUrl = criteria.FacebookGroupUrl })
                : JsonSerializer.Serialize(Vieclam24hScrapeInput.From(criteria)) };
        db.ScrapeRuns.Add(run);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        if (!string.IsNullOrWhiteSpace(queue))
        {
            try
            {
                await sqs.SendMessageAsync(new SendMessageRequest { QueueUrl = queue, MessageBody = JsonSerializer.Serialize(new ScrapeQueueMessage
                { RunId = run.Id, Platform = run.Platform, CriteriaJson = run.CriteriaJson }) });
                await PushBackSweepAsync();
            }
            catch
            {
                run.Status = ScrapeRunStatus.Failed; run.CompletedAt = DateTime.UtcNow;
                run.Message = "Không thể gửi yêu cầu cào. Chưa có kết quả mới.";
                await db.SaveChangesAsync();
            }
        }
        else if (serviceProvider != null)
        {
            // Chế độ Local: Chạy ngầm trực tiếp không cần SQS
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scopeService = serviceProvider.CreateScope();
                    var fetcher = scopeService.ServiceProvider.GetRequiredService<IDataFetcherService>();
                    await fetcher.ProcessScrapingRequestAsync(JsonSerializer.Serialize(new ScrapeQueueMessage { RunId = run.Id }));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Local Direct Scrape Error] {ex}");
                }
            });
        }
        else
        {
            run.Status = ScrapeRunStatus.Failed; run.CompletedAt = DateTime.UtcNow;
            run.Message = "Dịch vụ cào chưa được cấu hình.";
            await db.SaveChangesAsync();
        }

        return await StatusAsync(run.Id,ownerId,isAdmin) ?? throw new InvalidOperationException();
    }

    public async Task<JobSearchResponse> RetryAsync(Guid id, string ownerId, bool isAdmin)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(763412901)");
        if (await db.AccountIdentities.AnyAsync(i => i.CognitoSub == ownerId))
            throw new ScrapeAccessException("Tài khoản vừa được liên kết. Hãy tải lại trang trước khi tiếp tục.");
        var run = await db.ScrapeRuns.FindAsync(id) ?? throw new ArgumentException("Không tìm thấy lượt cào.");
        if (!isAdmin && run.OwnerId != ownerId) throw new ScrapeAccessException("Không có quyền truy cập lượt cào.");
        if (run.RawDataKey == null) throw new InvalidOperationException("Chưa có dữ liệu gốc để xử lý lại.");
        if (run.CreatedAt < RetryCutoff)
            throw new InvalidOperationException($"Dữ liệu gốc chỉ được giữ {RawDataRetentionDays} ngày nên không thể xử lý lại lượt này.");
        if (run.Status is not (ScrapeRunStatus.Partial or ScrapeRunStatus.Failed)) throw new InvalidOperationException("Chỉ xử lý lại lượt đã kết thúc với lỗi.");
        if (await db.ScrapeRuns.AnyAsync(r => r.OwnerId == run.OwnerId && (r.Status == ScrapeRunStatus.Pending || r.Status == ScrapeRunStatus.Scraping || r.Status == ScrapeRunStatus.Processing)))
            throw new InvalidOperationException("Đang có lượt khác chạy.");
        run.Status = ScrapeRunStatus.Processing; run.CompletedAt = null; run.StartedAt = DateTime.UtcNow; run.Message = "Đang xử lý lại dữ liệu đã lưu; không gọi Apify.";
        await db.SaveChangesAsync(); await tx.CommitAsync();
        var message = JsonSerializer.Serialize(new ScrapeQueueMessage
        {
            RunId = run.Id, RawDataKey = run.RawDataKey, ScrapedAt = run.CreatedAt
        });

        var queue = Environment.GetEnvironmentVariable("AI_PROCESSING_QUEUE_URL");
        if (!string.IsNullOrWhiteSpace(queue))
        {
            try
            {
                await sqs.SendMessageAsync(new SendMessageRequest { QueueUrl = queue, MessageBody = message });
                await PushBackSweepAsync();
            }
            catch { run.Status = ScrapeRunStatus.Failed; run.CompletedAt = DateTime.UtcNow; run.Message = "Không thể gửi yêu cầu xử lý lại."; await db.SaveChangesAsync(); }
        }
        else if (serviceProvider != null)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scopeService = serviceProvider.CreateScope();
                    var processor = scopeService.ServiceProvider.GetRequiredService<ScrapeProcessingService>();
                    await processor.ProcessAsync(message);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Local Direct Retry Error] {ex}");
                }
            });
        }

        return await StatusAsync(id,ownerId,isAdmin) ?? throw new InvalidOperationException();
    }

    /// <summary>One stored job for the detail page, or null when the id is unknown.</summary>
    public async Task<JobPostDto?> GetJobAsync(Guid id, CancellationToken ct = default, string? ownerSub = null)
    {
        var job = await db.JobPosts.AsNoTracking().Include(j => j.Locations).FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job is null) return null;
        var dto = job.ToDto();
        await statuses.AttachAsync(ownerSub, [dto], ct);
        return dto;
    }

    public async Task<JobSearchResponse?> StatusAsync(Guid id, string ownerId, bool isAdmin)
    {
        var run = await db.ScrapeRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && (isAdmin || r.OwnerId == ownerId));
        if (run == null) return null;
        var criteria = JsonSerializer.Deserialize<SearchCriteriaDto>(run.CriteriaJson) ?? new SearchCriteriaDto();
        criteria.Sources = [run.Platform];
        criteria.FacebookGroupId = run.FacebookGroupId ?? criteria.FacebookGroupId;
        if (run.Platform == "facebook") criteria.Keyword = criteria.FacebookSearchKeyword ?? "";
        // A run's results are never narrowed by the caller's marks; the marks are only shown.
        criteria.UserStatuses = [];
        var response = await ReadAsync(criteria, ownerId);
        response.CanRetry = run.RawDataKey != null && run.CreatedAt >= RetryCutoff
            && run.Status is ScrapeRunStatus.Partial or ScrapeRunStatus.Failed;
        response.RequestId = id; response.Status = run.Status; response.Message = run.Message;
        response.FetchedCount = run.FetchedCount; response.InsertedCount = run.InsertedCount;
        response.UpdatedCount = run.UpdatedCount; response.UnchangedCount = run.UnchangedCount;
        response.RejectedCount = run.RejectedCount; response.FailedCount = run.FailedCount;

        var (itemsRead, skippedExpired, skippedExperience) = ParseReadStats(run.ReadStatsJson);
        var isFacebook = run.Platform.Equals("facebook", StringComparison.OrdinalIgnoreCase);
        var readCount = !isFacebook && itemsRead.HasValue ? itemsRead.Value : run.FetchedCount;
        var receipts = string.IsNullOrWhiteSpace(run.ProcessingResultsJson)
            ? new Dictionary<string, string>()
            : ScrapeCatalogWriter.ReadReceipts(run);
        var progress = ScrapeOutcomeSummary.From(receipts, run.RequestedLimit, readCount);
        var breakdown = progress.Breakdown;
        if (!isFacebook)
            breakdown = breakdown with
            {
                Expired = breakdown.Expired + skippedExpired,
                OutsideExperience = breakdown.OutsideExperience + skippedExperience
            };
        response.TargetCount = progress.TargetCount; response.MatchedCount = progress.MatchedCount;
        response.ExaminedCount = progress.ExaminedCount; response.ReadCount = progress.ReadCount;
        response.Breakdown = breakdown; response.StopReason = run.StopReason;

        // The jobs this run matched, in the order the worker found them (receipts keep insertion order).
        var matchedIds = receipts.Where(entry => ScrapeOutcomes.IsMatching(entry.Value)).Select(entry => entry.Key).ToList();
        if (matchedIds.Count > 0)
        {
            var platform = run.Platform.ToLowerInvariant();
            var rows = await db.JobPosts.AsNoTracking().Include(j => j.Locations)
                .Where(j => j.Platform.ToLower() == platform && matchedIds.Contains(j.ExternalId)).ToListAsync();
            var order = new Dictionary<string, int>();
            for (var index = 0; index < matchedIds.Count; index++) order[matchedIds[index]] = index;
            response.RunJobs = rows.OrderBy(j => order[j.ExternalId]).Select(j => j.ToDto()).ToList();
            await statuses.AttachAsync(ownerId, response.RunJobs);
        }
        return response;
    }

    private static (int? ItemsRead, int SkippedExpired, int SkippedExperience) ParseReadStats(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return (null, 0, 0);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, 0, 0);
            int? Get(string name) => doc.RootElement.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number
                && p.TryGetInt32(out var v) && v >= 0 ? v : null;
            return (Get("ItemsRead"), Get("SkippedExpired") ?? 0, Get("SkippedExperience") ?? 0);
        }
        catch (JsonException) { return (null, 0, 0); }
    }
}
