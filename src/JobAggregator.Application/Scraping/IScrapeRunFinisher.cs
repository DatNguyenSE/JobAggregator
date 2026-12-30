namespace JobAggregator.Application.Scraping;

/// <summary>Closes a scrape run with its final status, stop reason and summary.</summary>
public interface IScrapeRunFinisher
{
    /// <param name="requestId">The run. Null or unknown does nothing.</param>
    /// <param name="error">A user-facing error: the run ends as failed, or partial when some items were handled.</param>
    /// <param name="sourceItemCount">How many items the source returned, when the workflow knows it.</param>
    Task FinishAsync(Guid? requestId, string? error = null, int? sourceItemCount = null);
}
