using System.Linq.Expressions;
using JobAggregator.Application.Abstractions;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core and PostgreSQL implementation of <see cref="IJobPostRepository"/>. A <see cref="JobSearchSpecification"/>
/// becomes one LINQ query; the few statements LINQ cannot express (an advisory lock, <c>unnest</c> over a text array,
/// a calendar day in a time zone) are SQL.
/// </summary>
public sealed class JobPostRepository(AppDbContext db) : IJobPostRepository
{
    public async Task<SearchKeyword> GetOrAddSearchKeywordAsync(string keyword, string location, string jobType,
        DateTime initialTimestamp)
    {
        // Stored trimmed and in lower case (by .NET, which knows Vietnamese capitals whatever the database locale),
        // so the unique index IX_SearchKeywords_Lower on lower(...) and this lookup always agree.
        var (key, area, type) = (keyword.Trim().ToLowerInvariant(), (location ?? "").Trim().ToLowerInvariant(),
            (jobType ?? "").Trim().ToLowerInvariant());
        var existing = await FindSearchKeywordAsync(key, area, type);
        if (existing is not null) return existing;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "SearchKeywords" ("Id", "Keyword", "Location", "JobType", "LastScrapedAt", "TotalJobsFound")
            VALUES ({Guid.NewGuid()}, {key}, {area}, {type}, {initialTimestamp}, 0)
            ON CONFLICT (lower("Keyword"), lower("Location"), lower("JobType")) DO NOTHING
            """);
        return await FindSearchKeywordAsync(key, area, type)
            ?? throw new InvalidOperationException("The search profile was neither found nor created.");
    }

    private Task<SearchKeyword?> FindSearchKeywordAsync(string keyword, string location, string jobType) =>
        db.SearchKeywords.FromSqlInterpolated($"""
            SELECT * FROM "SearchKeywords"
            WHERE lower("Keyword") = {keyword} AND lower("Location") = {location} AND lower("JobType") = {jobType}
            """).FirstOrDefaultAsync();

    public Task UpdateSearchKeywordAsync(SearchKeyword searchKeyword)
    {
        db.SearchKeywords.Update(searchKeyword);
        return Task.CompletedTask;
    }

    public async Task AddJobPostAsync(JobPost jobPost)
    {
        // Two workers can save the same job at once: the lock makes "look up, then insert or update" atomic per job.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({jobPost.Platform + ":" + jobPost.ExternalId}, 0))");
        var existing = await db.JobPosts.Include(j => j.Locations)
            .FirstOrDefaultAsync(j => j.Platform == jobPost.Platform && j.ExternalId == jobPost.ExternalId);
        if (existing == null)
        {
            await db.JobPosts.AddAsync(jobPost);
        }
        else
        {
            // A queue retry can deliver an older scrape result late; it must not overwrite newer data.
            if ((existing.LastScrapedAt ?? existing.CreatedAt) > (jobPost.LastScrapedAt ?? jobPost.CreatedAt))
            {
                await transaction.CommitAsync();
                return;
            }
            jobPost.Id = existing.Id;
            jobPost.CreatedAt = existing.CreatedAt;
            // Keep original search provenance. Retrieval now uses the job's own locations.
            jobPost.SearchKeywordId = existing.SearchKeywordId;
            db.Entry(existing).CurrentValues.SetValues(jobPost);
            if (jobPost.Locations.Count > 0)
            {
                db.JobLocations.RemoveRange(existing.Locations);
                existing.Locations = jobPost.Locations;
                foreach (var location in existing.Locations)
                {
                    location.JobPostId = existing.Id;
                    db.Entry(location).State = EntityState.Added;
                }
            }
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public Task<bool> ExistsAsync(Guid jobId, CancellationToken ct = default) =>
        db.JobPosts.AnyAsync(job => job.Id == jobId, ct);

    public Task<JobPost?> FindAsync(Guid jobId, CancellationToken ct = default) =>
        db.JobPosts.AsNoTracking().SingleOrDefaultAsync(j => j.Id == jobId, ct);

    public Task<JobPost?> FindWithLocationsAsync(Guid jobId, CancellationToken ct = default) =>
        db.JobPosts.AsNoTracking().Include(j => j.Locations).FirstOrDefaultAsync(j => j.Id == jobId, ct);

    public Task<List<JobPost>> FindByExternalIdsAsync(string platform, IReadOnlyCollection<string> externalIds,
        CancellationToken ct = default)
    {
        var ids = externalIds.ToList();
        return db.JobPosts.AsNoTracking().Include(j => j.Locations)
            .Where(j => j.Platform == platform && ids.Contains(j.ExternalId)).ToListAsync(ct);
    }

    public Task<List<JobPost>> FindManyWithLocationsAsync(IReadOnlyCollection<Guid> jobIds, CancellationToken ct = default)
    {
        var ids = jobIds.ToList();
        return db.JobPosts.AsNoTracking().Include(j => j.Locations).Where(j => ids.Contains(j.Id)).ToListAsync(ct);
    }

    public async Task<HashSet<string>> ExistingExternalIdsAsync(string platform, IReadOnlyCollection<string> externalIds,
        CancellationToken ct = default)
    {
        var ids = externalIds.ToArray();
        var found = await db.JobPosts.AsNoTracking()
            .Where(j => j.Platform == platform && ids.Contains(j.ExternalId))
            .Select(j => j.ExternalId).ToListAsync(ct);
        return found.ToHashSet();
    }

    public Task<Dictionary<string, JobPost>> FindMatchFactsAsync(string platform, IReadOnlyCollection<string> externalIds,
        CancellationToken ct = default)
    {
        var ids = externalIds.ToArray();
        return db.JobPosts.AsNoTracking().Where(j => j.Platform == platform && ids.Contains(j.ExternalId))
            .Select(j => new JobPost
            {
                ExternalId = j.ExternalId,
                Title = j.Title,
                Roles = j.Roles,
                EmployerName = j.EmployerName,
                JobInfo = j.JobInfo,
                ContentHash = j.ContentHash,
                LastScrapedAt = j.LastScrapedAt,
                ExpiresAt = j.ExpiresAt,
                ExperienceLevel = j.ExperienceLevel,
                SeniorityLevel = j.SeniorityLevel
            })
            .ToDictionaryAsync(j => j.ExternalId, ct);
    }

    public Task TouchSeenAsync(string platform, string externalId, DateTime observedAt, Guid? facebookGroupId,
        CancellationToken ct = default) =>
        db.JobPosts.Where(j => j.Platform == platform && j.ExternalId == externalId &&
                (j.LastScrapedAt == null || j.LastScrapedAt <= observedAt))
            .ExecuteUpdateAsync(update => update.SetProperty(j => j.LastScrapedAt, observedAt)
                .SetProperty(j => j.FacebookGroupId, facebookGroupId), ct);

    public Task<string?> KnownEmployerLogoAsync(string employerNameLower, CancellationToken ct = default) =>
        db.JobPosts.AsNoTracking()
            .Where(j => j.EmployerLogoUrl != null && j.EmployerName != null && j.EmployerName.ToLower() == employerNameLower)
            .OrderByDescending(j => j.LastScrapedAt)
            .Select(j => j.EmployerLogoUrl)
            .FirstOrDefaultAsync(ct);

    public Task<List<JobPost>> SearchPageAsync(JobSearchSpecification specification, int skip, int take,
        CancellationToken ct = default) =>
        Matching(specification).Include(j => j.Locations)
            .OrderByDescending(j => j.PostedDate).ThenBy(j => j.Id)
            .Skip(skip).Take(take).ToListAsync(ct);

    public Task<List<JobTextFacts>> SearchTextFactsAsync(JobSearchSpecification specification, int limit,
        CancellationToken ct = default) =>
        Matching(specification).OrderByDescending(j => j.PostedDate).ThenBy(j => j.Id)
            .Select(j => new JobTextFacts(j.Id, j.SalaryInfo, j.WorkingHours, j.WorkingDays))
            .Take(limit).ToListAsync(ct);

    public Task<int> CountAsync(JobSearchSpecification specification, CancellationToken ct = default) =>
        Matching(specification).CountAsync(ct);

    public async Task<IReadOnlyList<OccupationCount>> TopOccupationsAsync(string? platform, bool includeExpired, DateTime now,
        int take, CancellationToken cancellationToken = default)
    {
        var everyPlatform = platform is null;
        var only = platform ?? "";
        // Written as SQL: when this was added, EF Core 8 could not translate SelectMany over a text[] column.
        var rows = await db.Database.SqlQuery<OccupationRow>($"""
            SELECT label AS "Name", COUNT(*)::integer AS "Count"
            FROM "JobPosts" AS j CROSS JOIN LATERAL unnest(j."Occupations") AS label
            WHERE ({everyPlatform} OR j."Platform" = {only})
              AND ({includeExpired} OR j."ExpiresAt" IS NULL OR j."ExpiresAt" >= {now})
            GROUP BY label
            ORDER BY COUNT(*) DESC, label
            LIMIT {take}
            """).ToListAsync(cancellationToken);
        return rows.Select(row => new OccupationCount(row.Name, row.Count)).ToArray();
    }

    public Task<int> RecalculateEstimatedExpiryAsync(int days, CancellationToken cancellationToken = default) =>
        db.JobPosts.Where(j => j.ExpiryIsEstimated)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.ExpiresAt, j => j.PostedDate.AddDays(days)), cancellationToken);

    public async Task<IReadOnlyList<DailyJobCount>> NewJobsPerDayAsync(DateTime since, string timeZoneId,
        CancellationToken cancellationToken = default)
    {
        // Grouped by the calendar day in that time zone, not by the UTC day the timestamp is stored in.
        var rows = await db.Database.SqlQuery<DailyRow>($"""
            SELECT to_char((j."CreatedAt" AT TIME ZONE {timeZoneId})::date, 'YYYY-MM-DD') AS "Day",
                   j."Platform" AS "Platform",
                   COUNT(*)::integer AS "Count"
            FROM "JobPosts" AS j
            WHERE j."CreatedAt" >= {since}
            GROUP BY 1, 2
            """).ToListAsync(cancellationToken);
        return rows.Select(row => new DailyJobCount(row.Day, row.Platform, row.Count)).ToArray();
    }

    /// <summary>The stored jobs that meet every condition of the specification, untracked.</summary>
    private IQueryable<JobPost> Matching(JobSearchSpecification specification)
    {
        var jobs = db.JobPosts.AsNoTracking();
        foreach (var filter in specification.Filters) jobs = jobs.Where(filter);
        if (specification.Marks is { } marks) jobs = jobs.Where(MarkedAs(marks));
        return jobs;
    }

    /// <summary>
    /// The caller's marks as a subquery on <c>UserJobStatuses</c>, so the filter runs before paging and pages stay
    /// full. Without an account every job counts as unmarked.
    /// </summary>
    private Expression<Func<JobPost, bool>> MarkedAs(UserMarkFilter filter)
    {
        var marks = filter.Marks.ToArray();
        if (filter.AccountId is not Guid userId) return filter.Unmarked ? job => true : job => false;
        var rows = db.UserJobStatuses;
        if (filter.Unmarked && marks.Length == 0)
            return job => !rows.Any(row => row.AppUserId == userId && row.JobPostId == job.Id);
        if (!filter.Unmarked)
            return job => rows.Any(row => row.AppUserId == userId && row.JobPostId == job.Id && marks.Contains(row.Status));
        return job => !rows.Any(row => row.AppUserId == userId && row.JobPostId == job.Id && !marks.Contains(row.Status));
    }

    private sealed class OccupationRow
    {
        public string Name { get; set; } = "";
        public int Count { get; set; }
    }

    private sealed class DailyRow
    {
        public string Day { get; set; } = "";
        public string Platform { get; set; } = "";
        public int Count { get; set; }
    }
}

/// <summary>EF Core implementation of <see cref="INonJobVerdictRepository"/>.</summary>
public sealed class NonJobVerdictRepository(AppDbContext db) : INonJobVerdictRepository
{
    public Task DeleteExpiredAsync(DateTime now, CancellationToken ct = default) =>
        db.NonJobVerdicts.Where(v => v.ExpiresAt <= now).ExecuteDeleteAsync(ct);

    public Task<List<NonJobVerdict>> FindActiveAsync(string platform, IReadOnlyCollection<string> externalIds, DateTime now,
        CancellationToken ct = default)
    {
        var ids = externalIds.ToArray();
        return db.NonJobVerdicts.AsNoTracking()
            .Where(v => v.Platform == platform && ids.Contains(v.ExternalId) && v.ExpiresAt > now)
            .ToListAsync(ct);
    }

    public Task RememberAsync(NonJobVerdict verdict, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "NonJobVerdicts" ("Platform", "ExternalId", "ContentHash", "CreatedAt", "ExpiresAt")
            VALUES ({verdict.Platform}, {verdict.ExternalId}, {verdict.ContentHash}, {verdict.CreatedAt}, {verdict.ExpiresAt})
            ON CONFLICT ("Platform", "ExternalId", "ContentHash") DO UPDATE SET "ExpiresAt" = EXCLUDED."ExpiresAt"
            """, ct);
}

/// <summary>
/// EF Core implementation of <see cref="IUserJobRepository"/>. The writes are PostgreSQL upserts, so two requests of
/// the same person at once cannot both insert.
/// </summary>
public sealed class UserJobRepository(AppDbContext db) : IUserJobRepository
{
    public Task SetStatusAsync(Guid appUserId, Guid jobPostId, string status, DateTime now, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserJobStatuses" ("AppUserId", "JobPostId", "Status", "CreatedAt", "UpdatedAt")
            VALUES ({appUserId}, {jobPostId}, {status}, {now}, {now})
            ON CONFLICT ("AppUserId", "JobPostId") DO UPDATE SET
                "Status" = EXCLUDED."Status", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);

    public Task ClearStatusAsync(Guid appUserId, Guid jobPostId, CancellationToken ct = default) =>
        db.UserJobStatuses.Where(row => row.AppUserId == appUserId && row.JobPostId == jobPostId).ExecuteDeleteAsync(ct);

    public Task<Dictionary<Guid, string>> StatusesAsync(Guid appUserId, IReadOnlyCollection<Guid> jobPostIds,
        CancellationToken ct = default)
    {
        var ids = jobPostIds.ToList();
        return db.UserJobStatuses.AsNoTracking()
            .Where(row => row.AppUserId == appUserId && ids.Contains(row.JobPostId))
            .ToDictionaryAsync(row => row.JobPostId, row => row.Status, ct);
    }

    public Task LinkToOwnerAsync(ScrapeRun run, string platform, string externalId) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserScrapedJobs" AS link
                ("AppUserId", "JobPostId", "FirstScrapeRunId", "LastScrapeRunId", "FirstSeenAt", "LastSeenAt")
            SELECT u."Id", j."Id", {run.Id}, {run.Id}, {run.CreatedAt}, {run.CreatedAt}
            FROM "AppUsers" u CROSS JOIN "JobPosts" j
            WHERE u."CognitoSub" = {run.OwnerId}
                AND j."Platform" = {platform} AND j."ExternalId" = {externalId}
            ON CONFLICT ("AppUserId", "JobPostId") DO UPDATE SET
                "FirstScrapeRunId" = CASE
                    WHEN (EXCLUDED."FirstSeenAt", EXCLUDED."FirstScrapeRunId") <
                        (link."FirstSeenAt", link."FirstScrapeRunId")
                    THEN EXCLUDED."FirstScrapeRunId" ELSE link."FirstScrapeRunId" END,
                "LastScrapeRunId" = CASE
                    WHEN (EXCLUDED."LastSeenAt", EXCLUDED."LastScrapeRunId") >
                        (link."LastSeenAt", link."LastScrapeRunId")
                    THEN EXCLUDED."LastScrapeRunId" ELSE link."LastScrapeRunId" END,
                "FirstSeenAt" = LEAST(link."FirstSeenAt", EXCLUDED."FirstSeenAt"),
                "LastSeenAt" = GREATEST(link."LastSeenAt", EXCLUDED."LastSeenAt")
            """);

    public async Task<IReadOnlyList<ScrapedJobItem>> ScrapedJobsPageAsync(string ownerSub, string? platform, string? term,
        int skip, int take, CancellationToken ct = default)
    {
        var query = from link in db.UserScrapedJobs.AsNoTracking()
                    join user in db.AppUsers on link.AppUserId equals user.Id
                    join job in db.JobPosts on link.JobPostId equals job.Id
                    where user.CognitoSub == ownerSub
                    select new { link, job };
        if (platform is not null) query = query.Where(row => row.job.Platform == platform);
        if (term is not null)
            query = query.Where(row => row.job.Title.ToLower().Contains(term) ||
                (row.job.EmployerName ?? "").ToLower().Contains(term) ||
                (row.job.FacebookGroup != null && row.job.FacebookGroup.Name.ToLower().Contains(term)));
        return await query.OrderByDescending(row => row.link.LastSeenAt)
            .ThenByDescending(row => row.link.JobPostId)
            .Skip(skip).Take(take)
            .Select(row => new ScrapedJobItem(row.job.Id, row.job.Title, row.job.Platform,
                row.job.FacebookGroup == null ? null : row.job.FacebookGroup.Name,
                row.job.EmployerName, row.job.Location, row.job.SalaryInfo, row.job.SourceUrl,
                row.link.FirstSeenAt, row.link.LastSeenAt, row.job.EmployerLogoUrl))
            .ToListAsync(ct);
    }
}
