namespace JobAggregator.DataAccess.Entities;

public class AdminAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ActorSub { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public string Reason { get; set; } = "";
    public string BeforeJson { get; set; } = "{}";
    public string AfterJson { get; set; } = "{}";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
