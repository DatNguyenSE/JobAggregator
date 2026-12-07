namespace JobAggregator.DataAccess.Entities;

/// <summary>
/// Result of the last attempt to apply an AppUser's Active/Suspended status to one Cognito identity
/// (the primary sign-in and any linked Google sign-in). DB status is always authoritative and enforced
/// independently (see AccountIdentityMiddleware); this table only tracks whether Cognito has caught up,
/// so an admin can see and retry a partial failure instead of it staying invisible.
/// </summary>
public class IdentitySyncState
{
    public string CognitoSub { get; set; } = "";
    public Guid AppUserId { get; set; }
    public IdentitySyncStatus Status { get; set; } = IdentitySyncStatus.Synced;
    /// <summary>The AppUserStatus (Active/Suspended) this sync attempt was trying to apply.</summary>
    public string DesiredStatus { get; set; } = "Active";
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public enum IdentitySyncStatus
{
    Synced,
    Failed
}
