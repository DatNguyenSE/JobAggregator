namespace JobAggregator.DataAccess.Entities;

public class AccountLinkRequest
{
    public string TicketHash { get; set; } = "";
    public Guid AppUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string? CompletedBySub { get; set; }
}
