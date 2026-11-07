namespace JobAggregator.DataAccess.Entities;

// An explicitly verified login identity; Cognito profiles themselves remain intact.
public class AccountIdentity
{
    public string CognitoSub { get; set; } = "";
    public Guid AppUserId { get; set; }
    public string Provider { get; set; } = "Google";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
