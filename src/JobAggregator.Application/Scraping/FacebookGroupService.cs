using JobAggregator.Application.DTOs;
using JobAggregator.Application.Accounts;
using JobAggregator.Application.Common;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Application.Scraping;

/// <summary>
/// The Facebook groups the app knows: the list a user picks from, the group a new run reads (added the first time
/// its URL is seen), the group's public name, and a plan's daily group quota.
/// </summary>
public interface IFacebookGroupService
{
    /// <summary>
    /// The known Facebook groups, by name, with the provinces that have at least one group (for the filter).
    /// <paramref name="province"/> narrows the list to one province, or with <see cref="FacebookGroupService.NoProvince"/>
    /// to the groups without one.
    /// </summary>
    Task<FacebookGroupsPage> ListAsync(int page = 1, string? province = null, CancellationToken ct = default);

    /// <summary>
    /// The group a run reads: the stored one, or a new row for a group URL seen for the first time. The normalized
    /// URL is written back to <paramref name="criteria"/>. Nothing is saved here: the caller saves a new group
    /// together with its run.
    /// </summary>
    /// <exception cref="ScrapeValidationException">The group id is unknown, or neither an id nor a URL was given.</exception>
    Task<FacebookGroup> FindOrAddAsync(SearchCriteriaDto criteria, FacebookScrapeInput input, DateTime now);

    /// <summary>
    /// Replaces a placeholder group name (its numeric id) with the public name of the group. This is an HTTP
    /// request to Facebook, so the caller runs it after the run is committed and queued, never while the scrape lock
    /// is held. Best effort: without a name the next run of the group tries again.
    /// </summary>
    Task ResolveNameAsync(FacebookGroup group);

    /// <summary>
    /// Counts a group against the caller's daily quota. A group already counted today shares its slot. The row is
    /// saved with the run, before the source is called. A slot whose runs all failed before reading anything
    /// (<see cref="ScrapeRun.CountsTowardQuota"/>) is given back here, before the count.
    /// </summary>
    /// <exception cref="ScrapeAccessException">Today's groups are used up.</exception>
    Task ReserveDailySlotAsync(AppUser requester, PlanPolicy policy, Guid groupId, DateTime now);
}

/// <inheritdoc cref="IFacebookGroupService"/>
public sealed class FacebookGroupService(IFacebookGroupRepository groups, IScrapeQuotaRepository quotas,
    IUnitOfWork unitOfWork, IGroupNameResolver? names = null, ILogger<FacebookGroupService>? logger = null)
    : IFacebookGroupService
{
    private readonly ILogger _logger = logger ?? NullLogger<FacebookGroupService>.Instance;

    /// <summary>Value of the province filter that selects the groups without a province.</summary>
    public const string NoProvince = "__none__";

    public async Task<FacebookGroupsPage> ListAsync(int page = 1, string? province = null, CancellationToken ct = default)
    {
        page = ListPaging.Clamp(page);
        province = string.IsNullOrWhiteSpace(province) ? null : province.Trim();
        var provinces = await groups.ProvincesAsync(ct);
        var withoutProvince = province == NoProvince;
        var rows = await groups.ListPageAsync(withoutProvince ? null : province, withoutProvince,
            (page - 1) * ListPaging.PageSize, ListPaging.PageSize + 1, ct);
        return new FacebookGroupsPage(rows.Take(ListPaging.PageSize).ToArray(), page, rows.Count > ListPaging.PageSize, provinces);
    }

    public async Task<FacebookGroup> FindOrAddAsync(SearchCriteriaDto criteria, FacebookScrapeInput input, DateTime now)
    {
        FacebookGroup? group = null;
        if (criteria.FacebookGroupId.HasValue)
            group = await groups.FindForUpdateAsync(criteria.FacebookGroupId.Value)
                ?? throw new ScrapeValidationException("Nhóm không tồn tại.");
        if (group == null && string.IsNullOrWhiteSpace(criteria.FacebookGroupUrl))
            throw new ScrapeValidationException("Nhập URL nhóm Facebook.");
        var url = FacebookGroupInput.NormalizeGroupUrl(group?.CanonicalUrl ?? criteria.FacebookGroupUrl);
        criteria.FacebookGroupUrl = url;
        // Building the provider input rejects criteria the actor would refuse, before anything is saved.
        _ = FacebookGroupInput.Build(input with { FacebookGroupUrl = url }, criteria.MaxJobs);

        // The last URL segment is the numeric group id or the group's name.
        var slug = new Uri(url).Segments.Last().Trim('/');
        group ??= await groups.FindByUrlForUpdateAsync(url, slug);
        if (group == null)
        {
            group = new FacebookGroup
            {
                Id = Guid.NewGuid(), Name = slug, CanonicalUrl = url,
                ExternalGroupId = slug.All(char.IsDigit) ? slug : null, CreatedAt = now
            };
            groups.Add(group);
        }
        group.Province ??= GroupProvinceInference.Infer(group.Name);
        return group;
    }

    public async Task ResolveNameAsync(FacebookGroup group)
    {
        if (names is null || !GroupNameResolver.NeedsName(group.Name, group.ExternalGroupId)) return;
        var resolved = await names.ResolveAsync(group.CanonicalUrl);
        if (resolved == null) return;
        group.Name = resolved;
        group.Province ??= GroupProvinceInference.Infer(resolved);
        try
        {
            await unitOfWork.SaveChangesAsync();
        }
        catch (Exception error) when (error is PersistenceException or ConcurrencyConflictException)
        {
            _logger.LogWarning(error, "Group {GroupId}: the resolved name was not saved", group.Id);
        }
    }

    public async Task ReserveDailySlotAsync(AppUser requester, PlanPolicy policy, Guid groupId, DateTime now)
    {
        var day = ProAccess.DayOf(now);
        // A slot whose runs all failed before reading anything is free again.
        await quotas.ReleaseUnusedGroupsAsync(requester.Id, requester.CognitoSub, day);
        var alreadyUsed = await quotas.HasUsedGroupAsync(requester.Id, day.Day, groupId);
        if (!ProAccess.WithinGroups(alreadyUsed, await quotas.GroupsUsedAsync(requester.Id, requester.CognitoSub, day),
                policy.FacebookGroupLimit))
            throw new ScrapeAccessException($"Đã dùng đủ {policy.FacebookGroupLimit} nhóm hôm nay. Hạn mức reset lúc 00:00 giờ Việt Nam.");
        if (!alreadyUsed)
        {
            quotas.AddGroupUsage(new FacebookGroupDailyUsage
            {
                AppUserId = requester.Id, FacebookGroupId = groupId, UsageDay = day.Day, CreatedAt = now
            });
        }
    }
}
