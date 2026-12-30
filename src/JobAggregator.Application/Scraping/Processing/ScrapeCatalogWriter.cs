using System.Text.Json;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Catalog;

namespace JobAggregator.Application.Scraping.Processing;

/// <summary>
/// What both scrape workflows write to the catalog: the search profile of a run, the jobs (with their deadline and
/// a known employer logo), and the run's receipts and counters after each job.
/// </summary>
internal sealed class ScrapeCatalogWriter(IJobPostRepository repository, IUserJobRepository userJobs,
    ICatalogSettingsRepository settings, IUnitOfWork unitOfWork)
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
        await unitOfWork.SaveChangesAsync();
        return profile;
    }

    /// <summary>
    /// Days added to a posting date when a job states no deadline (admin-tunable, default 30).
    /// The settings table holds at most one row (CK_CatalogSettings_Singleton).
    /// </summary>
    public async Task<int> GetDefaultExpiryDaysAsync() =>
        (await settings.FindAsync())?.DefaultExpiryDays ?? CatalogSettings.DefaultExpiryDaysValue;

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
        return await repository.KnownEmployerLogoAsync(key);
    }

    public static Dictionary<string, string> ReadReceipts(ScrapeRun run) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(run.ProcessingResultsJson) ?? new();

    public async Task RecordProgressAsync(ScrapeRun run, Dictionary<string, string> receipts, string externalId,
        string jobPlatform)
    {
        // A matching job is linked to the run's owner ("Tin tôi đã cào"); other outcomes only update the counters.
        if (run.OwnerId is not null && ScrapeOutcomes.IsMatching(receipts[externalId]))
        {
            await userJobs.LinkToOwnerAsync(run, jobPlatform, externalId);
        }

        run.ProcessingResultsJson = JsonSerializer.Serialize(receipts);
        run.InsertedCount = receipts.Count(entry => entry.Value == ScrapeOutcomes.Inserted);
        run.UpdatedCount = receipts.Count(entry => entry.Value == ScrapeOutcomes.Updated);
        run.UnchangedCount = receipts.Count(entry => entry.Value == ScrapeOutcomes.Unchanged);
        run.RejectedCount = receipts.Count(entry => entry.Value == ScrapeOutcomes.Rejected);
        run.FailedCount = receipts.Values.Count(FacebookPostFailure.IsFailure);
        await unitOfWork.SaveChangesAsync();
    }
}
