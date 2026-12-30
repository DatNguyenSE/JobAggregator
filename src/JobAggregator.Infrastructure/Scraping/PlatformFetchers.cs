using JobAggregator.Application.Abstractions;
using JobAggregator.Application.Scraping;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Infrastructure.Scraping;

internal static class FetchDefaults
{
    /// <summary>Items read when a stored run carries no limit (runs created before limits were recorded).</summary>
    public const int Limit = 5;
}

/// <summary>Reads a Facebook group through Apify, then stages the images the vision model will need.</summary>
public sealed class FacebookFetcher(
    IConfiguration configuration, IRawDataStorage storage, HttpClient? client = null, HttpClient? imageClient = null,
    ILoggerFactory? loggers = null) : IPlatformFetcher
{
    /// <summary>Configuration key of the Apify API token (from Secrets Manager on AWS, appsettings on a developer machine).</summary>
    public const string ApifyKeySetting = "APIFY_API_KEY";

    private static readonly TimeSpan ApifyRequestTimeout = TimeSpan.FromSeconds(30);

    private readonly ILoggerFactory _loggers = loggers ?? NullLoggerFactory.Instance;

    public string Platform => Platforms.Facebook;

    public async Task<string> FetchAsync(ScrapeRun run, Func<string, Task>? onProviderRunStarted = null)
    {
        var input = FacebookScrapeInput.Read(run);
        var http = client ?? new HttpClient { Timeout = ApifyRequestTimeout };
        try
        {
            var scraper = new FacebookGroupScraper(http, configuration[ApifyKeySetting] ?? "", onProviderRunStarted,
                _loggers.CreateLogger<FacebookGroupScraper>());
            var raw = await scraper.ScrapeJobsAsJsonAsync(input,
                input.ReadCap is > 0 ? input.ReadCap.Value : input.MaxJobs > 0 ? input.MaxJobs : FetchDefaults.Limit);
            // Download the vision images now, while this function still has internet access, so processing does not need it.
            return await new FacebookImageStager(storage, imageClient, logger: _loggers.CreateLogger<FacebookImageStager>())
                .StageAsync(raw, run.Id);
        }
        finally
        {
            if (client is null) http.Dispose();
        }
    }
}

/// <summary>Reads Vieclam24h search results straight from the site.</summary>
public sealed class Vieclam24hFetcher(ILoggerFactory? loggers = null) : IPlatformFetcher
{
    private readonly ILoggerFactory _loggers = loggers ?? NullLoggerFactory.Instance;

    public string Platform => Platforms.Vieclam24h;

    public Task<string> FetchAsync(ScrapeRun run, Func<string, Task>? onProviderRunStarted = null)
    {
        var input = Vieclam24hScrapeInput.Read(run);
        return new ViecLam24hScraper(_loggers.CreateLogger<ViecLam24hScraper>())
            .ScrapeJobsAsJsonAsync(input, input.MaxJobs > 0 ? input.MaxJobs : FetchDefaults.Limit);
    }
}
