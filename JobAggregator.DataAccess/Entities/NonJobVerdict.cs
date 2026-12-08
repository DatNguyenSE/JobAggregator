namespace JobAggregator.DataAccess.Entities;

/// <summary>Cached "not a job post" verdict for a Facebook post, keyed by content so edits are re-evaluated.</summary>
public class NonJobVerdict
{
    public string Platform { get; set; } = null!;
    public string ExternalId { get; set; } = null!;
    public string ContentHash { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
