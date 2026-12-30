using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Abstractions;

/// <summary>Reads the posts or jobs of one platform for a run. Infrastructure has one per platform.</summary>
public interface IPlatformFetcher
{
    string Platform { get; }

    /// <summary>The raw data of the run, as JSON. <paramref name="onProviderRunStarted"/> receives the provider's run id.</summary>
    Task<string> FetchAsync(ScrapeRun run, Func<string, Task>? onProviderRunStarted = null);
}
