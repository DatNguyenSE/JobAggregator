namespace JobAggregator.DataAccess.Entities;

/// <summary>Application account. Cognito remains the source of login credentials and email.</summary>
public class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    // Identity from a validated Cognito token, never supplied by a profile form.
    public string CognitoSub { get; set; } = "";
    public string? Email { get; set; }
    public string? DisplayName { get; set; }
    public string? AvatarUrl { get; set; }
    public AppUserStatus Status { get; set; } = AppUserStatus.Active;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
}

public enum AppUserStatus
{
    Active,
    Suspended
}
