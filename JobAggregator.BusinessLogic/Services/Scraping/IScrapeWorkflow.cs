using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

internal interface IScrapeWorkflow
{
    Task<string> FetchAsync(ScrapeRun run);
    Task<int?> ProcessAsync(string raw, ScrapeRun run, DateTime observedAt);
}
