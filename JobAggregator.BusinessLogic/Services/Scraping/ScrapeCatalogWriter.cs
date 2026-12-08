using System.Text.Json;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using JobAggregator.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.BusinessLogic.Services.Scraping;

internal sealed class ScrapeCatalogWriter(AppDbContext db, IJobRepository repository)
{
    public async Task<SearchKeyword> GetOrCreateSearchProfileAsync(string keyword, string location, string jobType, DateTime initialTimestamp)
    {
        var existing = await repository.GetSearchKeywordAsync(keyword, location, jobType);
        if (existing is not null)
        {
            return existing;
        }

        var profile = new SearchKeyword { Id = Guid.NewGuid(), Keyword = keyword, Location = location,
            JobType = jobType, LastScrapedAt = initialTimestamp };
        await repository.AddSearchKeywordAsync(profile);
        await repository.SaveChangesAsync();
        return profile;
    }

    /// <summary>Days added to a posting date when a job states no deadline (admin-tunable, default 30).</summary>
    public async Task<int> GetDefaultExpiryDaysAsync() =>
        await db.CatalogSettings.AsNoTracking().Select(s => (int?)s.DefaultExpiryDays).FirstOrDefaultAsync()
        ?? CatalogSettings.DefaultExpiryDaysValue;

    /// <summary>Maximum post age in days the scrape pipeline accepts (admin-tunable, default 90).</summary>
    public async Task<int> GetMaxPostAgeDaysAsync() =>
        await db.CatalogSettings.AsNoTracking().Select(s => (int?)s.MaxPostAgeDays).FirstOrDefaultAsync()
        ?? CatalogSettings.DefaultMaxPostAgeDaysValue;

    /// <summary>Fills in the job's deadline (explicit, or estimated from <paramref name="defaultExpiryDays"/>) and saves it.</summary>
    public async Task SaveJobAsync(JobPost job, int defaultExpiryDays)
    {
        JobExpiry.Apply(job, defaultExpiryDays);
        job.EmployerLogoUrl ??= await FindKnownEmployerLogoAsync(job.EmployerName);
        await repository.AddJobPostAsync(job);
    }

    /// <summary>
    /// Reuses a logo already stored for an employer with exactly the same name (ignoring case), for example
    /// when a Facebook post names a company that Vieclam24h also lists. No match means no logo, never a guess.
    /// </summary>
    private async Task<string?> FindKnownEmployerLogoAsync(string? employerName)
    {
        var key = employerName?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(key) || key.Length < 3) return null;
        return await db.JobPosts.AsNoTracking()
            .Where(j => j.EmployerLogoUrl != null && j.EmployerName != null && j.EmployerName.ToLower() == key)
            .OrderByDescending(j => j.LastScrapedAt)
            .Select(j => j.EmployerLogoUrl)
            .FirstOrDefaultAsync();
    }

    public static Dictionary<string, string> ReadReceipts(ScrapeRun run) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(run.ProcessingResultsJson) ?? new();

    public async Task RecordProgressAsync(ScrapeRun run, Dictionary<string, string> receipts, string externalId,
        string jobPlatform)
    {
        if (run.OwnerId is not null && receipts[externalId] is "inserted" or "updated" or "unchanged")
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "UserScrapedJobs" AS link
                    ("AppUserId", "JobPostId", "FirstScrapeRunId", "LastScrapeRunId", "FirstSeenAt", "LastSeenAt")
                SELECT u."Id", j."Id", {run.Id}, {run.Id}, {run.CreatedAt}, {run.CreatedAt}
                FROM "AppUsers" u CROSS JOIN "JobPosts" j
                WHERE u."CognitoSub" = {run.OwnerId}
                    AND j."Platform" = {jobPlatform} AND j."ExternalId" = {externalId}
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
        }

        run.ProcessingResultsJson = JsonSerializer.Serialize(receipts);
        run.InsertedCount = receipts.Count(entry => entry.Value == "inserted");
        run.UpdatedCount = receipts.Count(entry => entry.Value == "updated");
        run.UnchangedCount = receipts.Count(entry => entry.Value == "unchanged");
        run.RejectedCount = receipts.Count(entry => entry.Value == "rejected");
        run.FailedCount = receipts.Values.Count(FacebookPostFailure.IsFailure);
        await db.SaveChangesAsync();
    }
}
