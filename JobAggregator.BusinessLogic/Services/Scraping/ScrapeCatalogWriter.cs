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

    public Task SaveJobAsync(JobPost job) => repository.AddJobPostAsync(job);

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
