using JobAggregator.Application.DTOs;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Abstractions;

/// <summary>
/// The scrape run aggregate (<see cref="ScrapeRun"/>). <c>...ForUpdateAsync</c> returns a tracked run: change it and
/// save with <see cref="IUnitOfWork"/>. Methods that say "at once" are single statements.
/// </summary>
public interface IScrapeRunRepository
{
    /// <summary>The run, tracked. A run already loaded in this unit of work is returned without a query.</summary>
    Task<ScrapeRun?> FindForUpdateAsync(Guid runId, CancellationToken ct = default);

    /// <summary>The run, detached, when the caller may see it: its owner, or any administrator.</summary>
    Task<ScrapeRun?> FindVisibleAsync(Guid runId, string ownerSub, bool isAdmin, CancellationToken ct = default);

    Task<ScrapeRun?> FindByIdempotencyKeyAsync(string ownerSub, string idempotencyKey, CancellationToken ct = default);

    void Add(ScrapeRun run);

    /// <summary>True when this owner has a run that is pending, scraping or processing.</summary>
    Task<bool> HasActiveRunAsync(string? ownerSub, CancellationToken ct = default);

    /// <summary>True when any run is pending, scraping or processing.</summary>
    Task<bool> AnyActiveAsync(CancellationToken ct = default);

    /// <summary>
    /// Closes as failed, at once, the active runs (of one owner, or of everyone when null) that started before
    /// <paramref name="startedBefore"/>. Returns how many were closed.
    /// </summary>
    Task<int> CloseStaleAsync(string? ownerSub, DateTime startedBefore, DateTime now, string message, CancellationToken ct = default);

    /// <summary>Moves a pending run to scraping, at once. Returns 0 when another worker claimed it first.</summary>
    Task<int> ClaimPendingAsync(Guid runId, DateTime startedAt, CancellationToken ct = default);

    /// <summary>How many runs were created since a moment, per status.</summary>
    Task<Dictionary<string, int>> CountByStatusSinceAsync(DateTime since, CancellationToken ct = default);

    /// <summary>What the runs created since a moment cost, summed over every account.</summary>
    Task<RunCostTotals> CostSinceAsync(DateTime since, CancellationToken ct = default);

    /// <summary>One page of an owner's runs, newest first.</summary>
    Task<IReadOnlyList<RunHistoryRow>> HistoryPageAsync(string ownerSub, int skip, int take, CancellationToken ct = default);

    /// <summary>An owner's runs since a moment, oldest first, at most <paramref name="max"/>.</summary>
    Task<IReadOnlyList<RunReportRow>> ReportRowsAsync(string ownerSub, DateTime since, int max, CancellationToken ct = default);
}

/// <summary>The summed cost of some runs: Apify in USD, and the model's tokens.</summary>
public sealed record RunCostTotals(decimal ApifyUsd, long ModelInputTokens, long ModelOutputTokens);

/// <summary>A run as the history page lists it.</summary>
public sealed record RunHistoryRow(Guid Id, string Platform, string? GroupName, string CriteriaJson, DateTime CreatedAt,
    DateTime? CompletedAt, string Status, string? Message, int RequestedLimit, int FetchedCount, int InsertedCount,
    int UpdatedCount, int UnchangedCount, int FailedCount, string? StopReason, bool HasRawData, int RetryCount);

/// <summary>A run as the usage and statistics reports read it.</summary>
public sealed record RunReportRow(Guid Id, string Platform, Guid? FacebookGroupId, string? GroupName, string CriteriaJson,
    DateTime CreatedAt, string Status, int RequestedLimit, int FetchedCount, int InsertedCount, int UpdatedCount,
    int UnchangedCount, string? StopReason);

/// <summary>One quota day: its date in Vietnam and the UTC instants it starts and ends.</summary>
public readonly record struct QuotaDay(DateOnly Day, DateTime StartUtc, DateTime EndUtc);

/// <summary>
/// The daily quotas of an account: the Facebook groups it has used on a day, and the jobs its runs asked for. Runs
/// that do not count (<see cref="ScrapeRun.CountsTowardQuota"/>) are left out of both. <paramref name="ownerSub"/>
/// is the subject the account's runs are owned by.
/// </summary>
public interface IScrapeQuotaRepository
{
    /// <summary>How many distinct Facebook groups the account used on this day, through runs that still count.</summary>
    Task<int> GroupsUsedAsync(Guid appUserId, string ownerSub, QuotaDay day, CancellationToken ct = default);

    Task<bool> HasUsedGroupAsync(Guid appUserId, DateOnly day, Guid groupId, CancellationToken ct = default);

    void AddGroupUsage(FacebookGroupDailyUsage usage);

    /// <summary>
    /// Gives back, at once, the group slots of this day whose runs all failed before reading anything. Returns how
    /// many slots were given back.
    /// </summary>
    Task<int> ReleaseUnusedGroupsAsync(Guid appUserId, string ownerSub, QuotaDay day, CancellationToken ct = default);

    /// <summary>The jobs the owner's runs of one platform asked for on this day, through runs that still count.</summary>
    Task<int> RequestedJobsAsync(string ownerSub, string platform, QuotaDay day, CancellationToken ct = default);
}

/// <summary>The Facebook groups that have been scraped.</summary>
public interface IFacebookGroupRepository
{
    /// <summary>Every province a group is tagged with, in order.</summary>
    Task<List<string>> ProvincesAsync(CancellationToken ct = default);

    /// <summary>
    /// One page of groups by name, with how many jobs each gave and how many posts its last complete run read.
    /// <paramref name="withoutProvince"/> lists the groups without a province; otherwise <paramref name="province"/>
    /// (null for every group).
    /// </summary>
    Task<IReadOnlyList<FacebookGroupItem>> ListPageAsync(string? province, bool withoutProvince, int skip, int take,
        CancellationToken ct = default);

    Task<FacebookGroup?> FindForUpdateAsync(Guid groupId, CancellationToken ct = default);

    /// <summary>The group with this canonical URL or this Facebook group id, tracked.</summary>
    Task<FacebookGroup?> FindByUrlForUpdateAsync(string canonicalUrl, string externalGroupId, CancellationToken ct = default);

    void Add(FacebookGroup group);
}
