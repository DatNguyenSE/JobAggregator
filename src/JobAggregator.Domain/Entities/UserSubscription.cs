namespace JobAggregator.Domain.Entities;

/// <summary>Commercial membership; never grants Cognito Admin permissions.</summary>
public class UserSubscription
{
    public Guid AppUserId { get; set; }
    public string PlanCode { get; set; } = PlanCodes.Free;
    public DateTime? ExpiresAt { get; set; }
    public int Version { get; set; } = 1;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
