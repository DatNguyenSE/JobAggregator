namespace JobAggregator.DataAccess.Entities;

public sealed class UserProfile
{
    public Guid AppUserId { get; set; }
    public string DesiredJobTitle { get; set; } = "";
    public string? Skills { get; set; }
    public int? ExperienceMonths { get; set; }
    public string? Province { get; set; }
    public string? District { get; set; }
    public string? PreferredShifts { get; set; }
    public long? SalaryMinVnd { get; set; }
    public long? SalaryMaxVnd { get; set; }
    public string? SalaryPeriod { get; set; }
    /// <summary>Name used when applying by email ({{ho_ten}}). Empty falls back to AppUser.DisplayName.</summary>
    public string? FullName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
