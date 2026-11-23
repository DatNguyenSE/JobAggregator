namespace JobAggregator.DataAccess.Entities;

public static class ScrapeRunStatus
{
    public const string Pending = "pending";
    public const string Scraping = "scraping";
    public const string Processing = "processing";
    public const string Complete = "complete";
    public const string Partial = "partial";
    public const string Failed = "failed";
}
