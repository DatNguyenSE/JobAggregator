using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Scraping.Processing;

internal interface IScrapeWorkflow
{
    Task<string> FetchAsync(ScrapeRun run);
    Task<int?> ProcessAsync(string raw, ScrapeRun run, DateTime observedAt);
}
