using JobAggregator.Application.Abstractions;
using JobAggregator.Application.DTOs;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="IScrapeRunRepository"/>.</summary>
public sealed class ScrapeRunRepository(AppDbContext db) : IScrapeRunRepository
{
    public async Task<ScrapeRun?> FindForUpdateAsync(Guid runId, CancellationToken ct = default) =>
        await db.ScrapeRuns.FindAsync([runId], ct);

    public Task<ScrapeRun?> FindVisibleAsync(Guid runId, string ownerSub, bool isAdmin, CancellationToken ct = default) =>
        db.ScrapeRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId && (isAdmin || r.OwnerId == ownerSub), ct);

    public Task<ScrapeRun?> FindByIdempotencyKeyAsync(string ownerSub, string idempotencyKey, CancellationToken ct = default) =>
        db.ScrapeRuns.AsNoTracking().FirstOrDefaultAsync(r => r.OwnerId == ownerSub && r.IdempotencyKey == idempotencyKey, ct);

    public void Add(ScrapeRun run) => db.ScrapeRuns.Add(run);

    public Task<bool> HasActiveRunAsync(string? ownerSub, CancellationToken ct = default) =>
        db.ScrapeRuns.AnyAsync(r => r.OwnerId == ownerSub && ScrapeRunStatus.Active.Contains(r.Status), ct);

    public Task<bool> AnyActiveAsync(CancellationToken ct = default) =>
        db.ScrapeRuns.AnyAsync(r => ScrapeRunStatus.Active.Contains(r.Status), ct);

    public Task<int> CloseStaleAsync(string? ownerSub, DateTime startedBefore, DateTime now, string message,
        CancellationToken ct = default) =>
        db.ScrapeRuns.Where(r => (ownerSub == null || r.OwnerId == ownerSub)
                && ScrapeRunStatus.Active.Contains(r.Status)
                && (r.StartedAt ?? r.CreatedAt) < startedBefore)
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, ScrapeRunStatus.Failed)
                .SetProperty(r => r.CompletedAt, now)
                .SetProperty(r => r.Message, message), ct);

    public Task<int> ClaimPendingAsync(Guid runId, DateTime startedAt, CancellationToken ct = default) =>
        db.ScrapeRuns.Where(r => r.Id == runId && r.Status == ScrapeRunStatus.Pending)
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, ScrapeRunStatus.Scraping)
                .SetProperty(r => r.StartedAt, startedAt), ct);

    public Task<Dictionary<string, int>> CountByStatusSinceAsync(DateTime since, CancellationToken ct = default) =>
        db.ScrapeRuns.AsNoTracking().Where(r => r.CreatedAt >= since)
            .GroupBy(r => r.Status).Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, ct);

    public async Task<RunCostTotals> CostSinceAsync(DateTime since, CancellationToken ct = default)
    {
        var totals = await db.ScrapeRuns.AsNoTracking().Where(r => r.CreatedAt >= since)
            .GroupBy(_ => 1)
            .Select(g => new RunCostTotals(g.Sum(r => r.ApifyCostUsd ?? 0), g.Sum(r => (long)r.ModelInputTokens),
                g.Sum(r => (long)r.ModelOutputTokens)))
            .FirstOrDefaultAsync(ct);
        return totals ?? new RunCostTotals(0, 0, 0);
    }

    public async Task<IReadOnlyList<RunHistoryRow>> HistoryPageAsync(string ownerSub, int skip, int take,
        CancellationToken ct = default) =>
        await db.ScrapeRuns.AsNoTracking()
            .Where(r => r.OwnerId == ownerSub)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip(skip).Take(take)
            .Select(r => new RunHistoryRow(r.Id, r.Platform, r.FacebookGroup == null ? null : r.FacebookGroup.Name,
                r.CriteriaJson, r.CreatedAt, r.CompletedAt, r.Status, r.Message, r.RequestedLimit, r.FetchedCount,
                r.InsertedCount, r.UpdatedCount, r.UnchangedCount, r.FailedCount, r.StopReason, r.RawDataKey != null,
                r.RetryCount))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<RunReportRow>> ReportRowsAsync(string ownerSub, DateTime since, int max,
        CancellationToken ct = default) =>
        await db.ScrapeRuns.AsNoTracking()
            .Where(r => r.OwnerId == ownerSub && r.CreatedAt >= since)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Take(max)
            .Select(r => new RunReportRow(r.Id, r.Platform, r.FacebookGroupId,
                r.FacebookGroup == null ? null : r.FacebookGroup.Name, r.CriteriaJson, r.CreatedAt, r.Status,
                r.RequestedLimit, r.FetchedCount, r.InsertedCount, r.UpdatedCount, r.UnchangedCount, r.StopReason))
            .ToListAsync(ct);
}

/// <summary>EF Core implementation of <see cref="IScrapeQuotaRepository"/>.</summary>
public sealed class ScrapeQuotaRepository(AppDbContext db) : IScrapeQuotaRepository
{
    public Task<int> GroupsUsedAsync(Guid appUserId, string ownerSub, QuotaDay day, CancellationToken ct = default)
    {
        var counting = CountingRuns(ownerSub, day);
        return db.FacebookGroupDailyUsages.CountAsync(x => x.AppUserId == appUserId && x.UsageDay == day.Day &&
            counting.Any(r => r.FacebookGroupId == x.FacebookGroupId), ct);
    }

    public Task<int> ReleaseUnusedGroupsAsync(Guid appUserId, string ownerSub, QuotaDay day, CancellationToken ct = default)
    {
        var counting = CountingRuns(ownerSub, day);
        return db.FacebookGroupDailyUsages
            .Where(x => x.AppUserId == appUserId && x.UsageDay == day.Day &&
                !counting.Any(r => r.FacebookGroupId == x.FacebookGroupId))
            .ExecuteDeleteAsync(ct);
    }

    public Task<int> RequestedJobsAsync(string ownerSub, string platform, QuotaDay day, CancellationToken ct = default) =>
        CountingRuns(ownerSub, day).Where(r => r.Platform == platform).SumAsync(r => r.RequestedLimit, ct);

    /// <summary>The owner's runs created on the day that still use up its quotas.</summary>
    private IQueryable<ScrapeRun> CountingRuns(string ownerSub, QuotaDay day) =>
        db.ScrapeRuns.Where(ScrapeRun.CountsTowardQuota)
            .Where(r => r.OwnerId == ownerSub && r.CreatedAt >= day.StartUtc && r.CreatedAt < day.EndUtc);

    public Task<bool> HasUsedGroupAsync(Guid appUserId, DateOnly day, Guid groupId, CancellationToken ct = default) =>
        db.FacebookGroupDailyUsages.AnyAsync(x => x.AppUserId == appUserId && x.UsageDay == day && x.FacebookGroupId == groupId, ct);

    public void AddGroupUsage(FacebookGroupDailyUsage usage) => db.FacebookGroupDailyUsages.Add(usage);
}

/// <summary>EF Core implementation of <see cref="IFacebookGroupRepository"/>.</summary>
public sealed class FacebookGroupRepository(AppDbContext db) : IFacebookGroupRepository
{
    public Task<List<string>> ProvincesAsync(CancellationToken ct = default) =>
        db.FacebookGroups.AsNoTracking().Where(g => g.Province != null)
            .Select(g => g.Province!).Distinct().OrderBy(p => p).ToListAsync(ct);

    public async Task<IReadOnlyList<FacebookGroupItem>> ListPageAsync(string? province, bool withoutProvince, int skip,
        int take, CancellationToken ct = default)
    {
        var groups = db.FacebookGroups.AsNoTracking();
        if (withoutProvince) groups = groups.Where(g => g.Province == null);
        else if (province is not null) groups = groups.Where(g => g.Province == province);
        return await groups.OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Skip(skip).Take(take)
            .Select(g => new FacebookGroupItem(g.Id, g.Name, g.CanonicalUrl, g.Province, g.LastSuccessfulScrapedAt,
                db.JobPosts.Count(j => j.FacebookGroupId == g.Id),
                db.ScrapeRuns.Where(r => r.FacebookGroupId == g.Id && r.Status == ScrapeRunStatus.Complete)
                    .OrderByDescending(r => r.CompletedAt).Select(r => (int?)r.FetchedCount).FirstOrDefault()))
            .ToListAsync(ct);
    }

    public async Task<FacebookGroup?> FindForUpdateAsync(Guid groupId, CancellationToken ct = default) =>
        await db.FacebookGroups.FindAsync([groupId], ct);

    public Task<FacebookGroup?> FindByUrlForUpdateAsync(string canonicalUrl, string externalGroupId,
        CancellationToken ct = default) =>
        db.FacebookGroups.FirstOrDefaultAsync(g =>
            g.CanonicalUrl == canonicalUrl || (g.ExternalGroupId != null && g.ExternalGroupId == externalGroupId), ct);

    public void Add(FacebookGroup group) => db.FacebookGroups.Add(group);
}
