using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.BusinessLogic.Services.Scrapers;
using JobAggregator.DataAccess.Entities;
using Microsoft.Extensions.Configuration;

namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>
/// Reads one platform's source and returns the raw JSON to store. It needs no database: everything it uses comes from
/// the run's <c>Id</c>, <c>Platform</c> and <c>CriteriaJson</c>, so it can run in a function that has no access to it.
/// </summary>
public interface IPlatformFetcher
{
    /// <summary>The <see cref="ScrapeRun.Platform"/> this fetcher serves (also the workflow key).</summary>
    string Platform { get; }

    /// <param name="run">Only <c>Id</c>, <c>Platform</c> and <c>CriteriaJson</c> are read.</param>
    /// <param name="onProviderRunStarted">Called with the provider's run id as soon as it is known (diagnostics only).</param>
    Task<string> FetchAsync(ScrapeRun run, Func<string, Task>? onProviderRunStarted = null);
}

/// <summary>Reads a Facebook group through Apify, then stages the images the vision model will need.</summary>
public sealed class FacebookFetcher(
    IConfiguration configuration, IS3StorageService storage, HttpClient? client = null, HttpClient? imageClient = null)
    : IPlatformFetcher
{
    public string Platform => "facebook";

    public async Task<string> FetchAsync(ScrapeRun run, Func<string, Task>? onProviderRunStarted = null)
    {
        var input = FacebookScrapeInput.Read(run);
        var http = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        try
        {
            var scraper = new FacebookGroupScraper(http, configuration["APIFY_API_KEY"] ?? "", onProviderRunStarted);
            var raw = await scraper.ScrapeJobsAsJsonAsync(input,
                input.ReadCap is > 0 ? input.ReadCap.Value : input.MaxJobs > 0 ? input.MaxJobs : 5);
            // Download the vision images now, while this function still has internet access, so processing does not need it.
            return await new FacebookImageStager(storage, imageClient).StageAsync(raw, run.Id);
        }
        finally
        {
            if (client is null) http.Dispose();
        }
    }
}

/// <summary>Reads Vieclam24h search results straight from the site.</summary>
public sealed class Vieclam24hFetcher : IPlatformFetcher
{
    public string Platform => "vieclam24h";

    public Task<string> FetchAsync(ScrapeRun run, Func<string, Task>? onProviderRunStarted = null)
    {
        var input = Vieclam24hScrapeInput.Read(run);
        return new ViecLam24hScraper().ScrapeJobsAsJsonAsync(input, input.MaxJobs > 0 ? input.MaxJobs : 5);
    }
}
