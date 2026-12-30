namespace JobAggregator.Application.Scraping.Fetching;

/// <summary>The fetch step of a run when the worker has database access (a developer machine, or an older queue message).</summary>
public interface IDataFetcherService
{
    /// <summary>Reads the source of the run named in the queue message, stores the raw data and hands the run to processing.</summary>
    Task ProcessScrapingRequestAsync(string rawMessageBody);
}
