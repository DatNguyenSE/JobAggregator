namespace JobAggregator.DataAccess.Entities;

/// <summary>An account's own mark on a job: applied or rejected. One row per account and job; no row means unmarked.</summary>
public sealed class UserJobStatus
{
    public const string Applied = "applied";
    public const string Rejected = "rejected";

    public Guid AppUserId { get; set; }
    public Guid JobPostId { get; set; }
    public string Status { get; set; } = Applied;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public static bool IsValid(string? status) => status is Applied or Rejected;
}
