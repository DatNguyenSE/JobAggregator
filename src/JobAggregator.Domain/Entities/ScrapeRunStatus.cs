namespace JobAggregator.Domain.Entities;

/// <summary>Lifecycle of a scrape run: pending, scraping, processing, then complete, partial or failed.</summary>
public static class ScrapeRunStatus
{
    public const string Pending = "pending";
    public const string Scraping = "scraping";
    public const string Processing = "processing";
    public const string Complete = "complete";
    public const string Partial = "partial";
    public const string Failed = "failed";

    /// <summary>The statuses of a run that is still in progress (usable in a query: <c>Active.Contains(run.Status)</c>).</summary>
    public static readonly string[] Active = [Pending, Scraping, Processing];

    public static bool IsActive(string? status) => status is Pending or Scraping or Processing;
}
