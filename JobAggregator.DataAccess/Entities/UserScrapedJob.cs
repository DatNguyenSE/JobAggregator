namespace JobAggregator.DataAccess.Entities;

public sealed class UserScrapedJob
{
    public Guid AppUserId { get; set; }
    public Guid JobPostId { get; set; }
    public Guid FirstScrapeRunId { get; set; }
    public Guid LastScrapeRunId { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
}
