namespace JobAggregator.DataAccess.Entities;

/// <summary>A daily group slot reserved atomically with an accepted crawl request.</summary>
public class FacebookGroupDailyUsage
{
    public Guid AppUserId { get; set; }
    public Guid FacebookGroupId { get; set; }
    public DateOnly UsageDay { get; set; }
    public DateTime CreatedAt { get; set; }
}
