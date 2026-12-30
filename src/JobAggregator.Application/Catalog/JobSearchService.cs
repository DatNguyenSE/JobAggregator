using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.Catalog.Matching;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Application.Common;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using JobFilter = System.Linq.Expressions.Expression<System.Func<JobAggregator.Domain.Entities.JobPost, bool>>;

namespace JobAggregator.Application.Catalog;

/// <summary>
/// Reads the stored jobs: the filtered search behind the Home page and a run's results, one job for the detail
/// page, and the most common occupation labels. Nothing here starts a scrape or writes to the database.
/// </summary>
public interface IJobSearchService
{
    /// <summary>
    /// Stored-job search. With <paramref name="ownerSub"/>, each job carries the caller's own mark and
    /// <see cref="SearchCriteriaDto.UserStatuses"/> can filter by it.
    /// </summary>
    Task<JobSearchResponse> SearchAsync(SearchCriteriaDto criteria, string? ownerSub = null);

    /// <summary>One stored job for the detail page, or null when the id is unknown.</summary>
    Task<JobPostDto?> GetJobAsync(Guid id, CancellationToken ct = default, string? ownerSub = null);

    /// <summary>
    /// The stored jobs of one platform with the given external ids, returned in the order of the ids, each with the
    /// caller's own mark. Ids without a stored job are skipped.
    /// </summary>
    Task<List<JobPostDto>> GetByExternalIdsAsync(string platform, List<string> externalIds, string? ownerSub);

    /// <summary>
    /// The most common occupation labels among a source's stored jobs, for the Home filter chips. The API reads
    /// them through <c>ICatalogCache</c>, which keeps the answer for a short while.
    /// </summary>
    Task<IReadOnlyList<OccupationCount>> TopOccupationsAsync(string source, int take, bool includeExpired,
        CancellationToken ct = default);
}

/// <inheritdoc cref="IJobSearchService"/>
public sealed class JobSearchService(IJobPostRepository jobs, IJobUserStatusService statuses) : IJobSearchService
{
    /// <summary>Largest page a search may ask for.</summary>
    private const int MaxPageSize = 50;

    // Shifts and salary are read from free text, which SQL cannot do. So the newest matching rows (a bounded
    // number) are checked in memory, and only the requested page is loaded in full.
    private const int TextFilterScanLimit = 2000;

    public async Task<JobSearchResponse> SearchAsync(SearchCriteriaDto criteria, string? ownerSub = null)
    {
        var source = CriteriaSources.ForSearch(criteria);
        var wantedStatuses = JobUserStatusService.NormalizeFilter(criteria.UserStatuses);
        var page = ListPaging.Clamp(criteria.Page);
        var size = Math.Clamp(criteria.PageSize, 1, MaxPageSize);
        // An unknown label is kept as typed so it matches nothing, rather than silently dropping the filter.
        var occupation = string.IsNullOrWhiteSpace(criteria.Occupation) ? null
            : OccupationCatalog.Canonicalize(criteria.Occupation) ?? criteria.Occupation.Trim();
        var extraFilters = new List<JobFilter>();
        if (criteria.ExperienceLevels is { Length: > 0 }) extraFilters.Add(ExperienceLevels.Predicate(criteria.ExperienceLevels));
        if (criteria.SeniorityLevels is { Length: > 0 }) extraFilters.Add(SeniorityLevels.Predicate(criteria.SeniorityLevels));
        // Profile filter. Occupations and skills run in SQL; shifts and salary are free text, so they run below.
        var wantedOccupations = (criteria.Occupations ?? [])
            .Select(label => OccupationCatalog.Canonicalize(label) ?? (label ?? "").Trim())
            .Where(label => label != "").Distinct().ToArray();
        if (wantedOccupations.Length > 0) extraFilters.Add(OccupationMatch.Predicate(wantedOccupations));
        var skillPhrases = SkillPhrases.Normalize(criteria.Skills);
        if (skillPhrases.Length > 0) extraFilters.Add(SkillPhrases.Predicate(skillPhrases));
        // "all" reads both platforms at once. Facebook posts are matched by title/roles (FacebookJobKeyword),
        // Vieclam24h jobs by the wider keyword rule, so with a keyword each platform uses its own rule.
        var keyword = criteria.Keyword ?? "";
        var all = source == Platforms.All;
        if (all && keyword.Trim() != "")
        {
            var key = keyword.Trim().ToLowerInvariant();
            JobFilter isFacebook = j => j.Platform == Platforms.Facebook;
            JobFilter notFacebook = j => j.Platform != Platforms.Facebook;
            JobFilter wide = j => j.Title.ToLower().Contains(key)
                || j.Roles.Any(role => role.ToLower().Contains(key))
                || (j.EmployerName ?? "").ToLower().Contains(key)
                || j.Occupations.Any(label => label.ToLower().Contains(key)) || j.SearchKeyword.Keyword.ToLower() == key;
            extraFilters.Add(PredicateBuilder.AnyOf<JobPost>([
                PredicateBuilder.AllOf(isFacebook, FacebookJobKeyword.Build(keyword)),
                PredicateBuilder.AllOf(notFacebook, wide)]));
        }
        string[] platforms = all ? [Platforms.Facebook, Platforms.Vieclam24h] : [source];
        var search = new JobSearchSpecification(JobSearchQuery.Filters(source == Platforms.Vieclam24h ? keyword : "",
            criteria.Location ?? "", criteria.JobType ?? "", null, platforms, occupation,
            criteria.IncludeExpired ? null : DateTime.UtcNow, extraFilters.Count > 0 ? extraFilters : null));
        // The caller's own marks are a condition of the query too, applied before paging, so pages stay full.
        if (wantedStatuses.Length > 0)
            search.Marks = JobUserStatusService.MarkFilter(await statuses.AccountIdAsync(ownerSub), wantedStatuses);
        if (source == Platforms.Facebook)
        {
            // No group chosen = every group.
            if (criteria.FacebookGroupId.HasValue)
                search.Where(j => j.FacebookGroupId == criteria.FacebookGroupId);
            search.Where(FacebookJobKeyword.Build(keyword));
        }
        else if (all && criteria.FacebookGroupId.HasValue)
        {
            // A group only narrows Facebook posts; Vieclam24h jobs stay.
            search.Where(j => j.FacebookGroupId == criteria.FacebookGroupId || j.Platform != Platforms.Facebook);
        }

        var wantedShifts = ShiftMatcher.Normalize(criteria.Shifts);
        var salaryWanted = SalaryMatcher.IsWanted(criteria.SalaryMinVnd, criteria.SalaryMaxVnd);
        var rows = wantedShifts.Length == 0 && !salaryWanted
            ? await jobs.SearchPageAsync(search, (page - 1) * size, size + 1)
            : await SearchWithTextFiltersAsync(search, page, size, wantedShifts, criteria);
        var found = rows.Take(size).Select(j => j.ToDto()).ToList();
        await statuses.AttachAsync(ownerSub, found);
        return new JobSearchResponse { Jobs = found,
            RequestedCount = size, Page = page, HasMore = rows.Count > size, FacebookGroupId = criteria.FacebookGroupId };
    }

    private async Task<List<JobPost>> SearchWithTextFiltersAsync(JobSearchSpecification search, int page, int size,
        string[] wantedShifts, SearchCriteriaDto criteria)
    {
        var facts = await jobs.SearchTextFactsAsync(search, TextFilterScanLimit);
        var period = criteria.SalaryPeriod?.Trim().ToLowerInvariant();
        var pageIds = facts
            .Where(f => ShiftMatcher.Matches(f.WorkingHours, f.WorkingDays, wantedShifts)
                && SalaryMatcher.Matches(f.SalaryInfo, criteria.SalaryMinVnd, criteria.SalaryMaxVnd, period))
            .Select(f => f.Id).Skip((page - 1) * size).Take(size + 1).ToList();
        if (pageIds.Count == 0) return [];
        var loaded = (await jobs.FindManyWithLocationsAsync(pageIds)).ToDictionary(j => j.Id);
        return pageIds.Where(loaded.ContainsKey).Select(id => loaded[id]).ToList();
    }

    public async Task<JobPostDto?> GetJobAsync(Guid id, CancellationToken ct = default, string? ownerSub = null)
    {
        var job = await jobs.FindWithLocationsAsync(id, ct);
        if (job is null) return null;
        var dto = job.ToDto();
        await statuses.AttachAsync(ownerSub, [dto], ct);
        return dto;
    }

    public async Task<List<JobPostDto>> GetByExternalIdsAsync(string platform, List<string> externalIds, string? ownerSub)
    {
        var rows = await jobs.FindByExternalIdsAsync(platform, externalIds);
        var order = new Dictionary<string, int>();
        for (var index = 0; index < externalIds.Count; index++) order[externalIds[index]] = index;
        var found = rows.OrderBy(j => order[j.ExternalId]).Select(j => j.ToDto()).ToList();
        await statuses.AttachAsync(ownerSub, found);
        return found;
    }

    /// <summary>Most occupation labels one request can ask for.</summary>
    public const int MaxOccupationLabels = 60;

    /// <summary>
    /// Checks what a caller asked of <see cref="TopOccupationsAsync"/> and returns it in the form the query uses:
    /// the source trimmed and lower case, the number of labels within 1..<see cref="MaxOccupationLabels"/>.
    /// </summary>
    /// <exception cref="ScrapeValidationException">The source is neither a platform nor "all".</exception>
    public static (string Platform, int Take) OccupationQuery(string? source, int take)
    {
        var platform = (source ?? "").Trim().ToLowerInvariant();
        if (platform != Platforms.All && !Platforms.IsKnown(platform))
            throw new ScrapeValidationException("Chọn nguồn Facebook, Vieclam24h hoặc tất cả.");
        return (platform, Math.Clamp(take, 1, MaxOccupationLabels));
    }

    public async Task<IReadOnlyList<OccupationCount>> TopOccupationsAsync(string source, int take, bool includeExpired,
        CancellationToken ct = default)
    {
        (var platform, take) = OccupationQuery(source, take);
        return await jobs.TopOccupationsAsync(platform == Platforms.All ? null : platform, includeExpired, DateTime.UtcNow,
            take, ct);
    }
}
