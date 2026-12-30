using JobAggregator.Application.DTOs;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Abstractions;

/// <summary>
/// The job catalog: the stored jobs with their locations, and the search profiles they were found under. Reads
/// return detached copies. Searches take a <see cref="JobSearchSpecification"/>, which holds the business rules
/// of a search; the repository only runs it.
/// </summary>
public interface IJobPostRepository
{
    /// <summary>
    /// The stored search profile (keyword, location, job type; trimmed, compared ignoring case), tracked. It is
    /// created at once when missing; a unique index makes two workers that race here share one row.
    /// </summary>
    Task<SearchKeyword> GetOrAddSearchKeywordAsync(string keyword, string location, string jobType, DateTime initialTimestamp);

    Task UpdateSearchKeywordAsync(SearchKeyword searchKeyword);

    /// <summary>
    /// Inserts the job, or updates the stored one with the same Platform and ExternalId, and saves at once. An
    /// older scrape result that arrives late never overwrites newer data.
    /// </summary>
    Task AddJobPostAsync(JobPost jobPost);

    Task<bool> ExistsAsync(Guid jobId, CancellationToken ct = default);

    /// <summary>The job without its locations.</summary>
    Task<JobPost?> FindAsync(Guid jobId, CancellationToken ct = default);

    Task<JobPost?> FindWithLocationsAsync(Guid jobId, CancellationToken ct = default);

    /// <summary>The jobs of one platform with these external ids, with their locations, in no particular order.</summary>
    Task<List<JobPost>> FindByExternalIdsAsync(string platform, IReadOnlyCollection<string> externalIds, CancellationToken ct = default);

    /// <summary>The jobs with these ids, with their locations, in no particular order.</summary>
    Task<List<JobPost>> FindManyWithLocationsAsync(IReadOnlyCollection<Guid> jobIds, CancellationToken ct = default);

    /// <summary>The external ids among <paramref name="externalIds"/> that already have a stored job of this platform.</summary>
    Task<HashSet<string>> ExistingExternalIdsAsync(string platform, IReadOnlyCollection<string> externalIds, CancellationToken ct = default);

    /// <summary>
    /// What the Facebook workflow compares a post with: title, roles, employer, text, content hash, last sighting,
    /// deadline and levels of each stored job, by external id. Nothing else is loaded.
    /// </summary>
    Task<Dictionary<string, JobPost>> FindMatchFactsAsync(string platform, IReadOnlyCollection<string> externalIds, CancellationToken ct = default);

    /// <summary>
    /// Records, at once, that a stored job was seen again at <paramref name="observedAt"/> in this group, unless a
    /// later sighting is already stored.
    /// </summary>
    Task TouchSeenAsync(string platform, string externalId, DateTime observedAt, Guid? facebookGroupId, CancellationToken ct = default);

    /// <summary>The logo of the most recently seen job of an employer with exactly this name (lower case), or null.</summary>
    Task<string?> KnownEmployerLogoAsync(string employerNameLower, CancellationToken ct = default);

    /// <summary>One page of the matching jobs, newest posting first, with their locations.</summary>
    Task<List<JobPost>> SearchPageAsync(JobSearchSpecification specification, int skip, int take, CancellationToken ct = default);

    /// <summary>The free-text facts of the newest matching jobs, at most <paramref name="limit"/>, newest posting first.</summary>
    Task<List<JobTextFacts>> SearchTextFactsAsync(JobSearchSpecification specification, int limit, CancellationToken ct = default);

    Task<int> CountAsync(JobSearchSpecification specification, CancellationToken ct = default);

    /// <summary>
    /// The most common occupation labels among the stored jobs of one platform (or of every platform), most
    /// common first and then by name. Expired jobs count only with <paramref name="includeExpired"/>.
    /// </summary>
    Task<IReadOnlyList<OccupationCount>> TopOccupationsAsync(string? platform, bool includeExpired, DateTime now, int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets every estimated deadline (a source stated none) to <paramref name="days"/> after the job was posted, at
    /// once. Returns how many jobs changed.
    /// </summary>
    Task<int> RecalculateEstimatedExpiryAsync(int days, CancellationToken cancellationToken = default);

    /// <summary>New jobs per calendar day in <paramref name="timeZoneId"/> and per platform, since a moment.</summary>
    Task<IReadOnlyList<DailyJobCount>> NewJobsPerDayAsync(DateTime since, string timeZoneId,
        CancellationToken cancellationToken = default);
}

/// <summary>New jobs of one platform on one day (<c>yyyy-MM-dd</c>).</summary>
public sealed record DailyJobCount(string Day, string Platform, int Count);

/// <summary>The free-text fields of a job that the shift and salary filters read.</summary>
public sealed record JobTextFacts(Guid Id, string? SalaryInfo, string? WorkingHours, string? WorkingDays);

/// <summary>Posts remembered as "not a job", so the next run does not ask the model again.</summary>
public interface INonJobVerdictRepository
{
    Task DeleteExpiredAsync(DateTime now, CancellationToken ct = default);

    /// <summary>The unexpired verdicts of these posts.</summary>
    Task<List<NonJobVerdict>> FindActiveAsync(string platform, IReadOnlyCollection<string> externalIds, DateTime now,
        CancellationToken ct = default);

    /// <summary>Remembers, at once, that this content of a post is not a job, until the verdict expires.</summary>
    Task RememberAsync(NonJobVerdict verdict, CancellationToken ct = default);
}

/// <summary>What one account keeps about jobs: its marks ("applied", "rejected") and the jobs its runs found.</summary>
public interface IUserJobRepository
{
    /// <summary>Sets the account's mark on a job, at once.</summary>
    Task SetStatusAsync(Guid appUserId, Guid jobPostId, string status, DateTime now, CancellationToken ct = default);

    /// <summary>Removes the account's mark on a job, at once.</summary>
    Task ClearStatusAsync(Guid appUserId, Guid jobPostId, CancellationToken ct = default);

    /// <summary>The account's marks on these jobs, by job id.</summary>
    Task<Dictionary<Guid, string>> StatusesAsync(Guid appUserId, IReadOnlyCollection<Guid> jobPostIds, CancellationToken ct = default);

    /// <summary>
    /// Records, at once, that the run's owner found the stored job (<c>Platform</c>, <c>ExternalId</c>). A run seen
    /// again keeps the earliest first sighting and the latest last one.
    /// </summary>
    Task LinkToOwnerAsync(ScrapeRun run, string platform, string externalId);

    /// <summary>
    /// One page of the jobs an owner's runs found, most recently seen first. <paramref name="platform"/> and
    /// <paramref name="term"/> (lower case, in title, employer or group name) narrow it when given.
    /// </summary>
    Task<IReadOnlyList<ScrapedJobItem>> ScrapedJobsPageAsync(string ownerSub, string? platform, string? term, int skip, int take,
        CancellationToken ct = default);
}
