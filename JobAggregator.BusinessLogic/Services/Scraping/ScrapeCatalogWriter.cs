using System.Text.Json;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using JobAggregator.DataAccess.Repositories;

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

    public Task RecordProgressAsync(ScrapeRun run, Dictionary<string, string> receipts)
    {
        run.ProcessingResultsJson = JsonSerializer.Serialize(receipts);
        run.InsertedCount = receipts.Count(entry => entry.Value == "inserted");
        run.UpdatedCount = receipts.Count(entry => entry.Value == "updated");
        run.UnchangedCount = receipts.Count(entry => entry.Value == "unchanged");
        run.RejectedCount = receipts.Count(entry => entry.Value == "rejected");
        run.FailedCount = receipts.Values.Count(FacebookPostFailure.IsFailure);
        return db.SaveChangesAsync();
    }
}
