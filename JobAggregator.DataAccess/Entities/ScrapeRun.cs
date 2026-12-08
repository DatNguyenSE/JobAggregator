namespace JobAggregator.DataAccess.Entities;

public class ScrapeRun
{
    // Request ownership and input.
    public Guid Id { get; set; }
    public string? OwnerId { get; set; }
    public string Platform { get; set; } = "";
    public Guid? FacebookGroupId { get; set; }
    public FacebookGroup? FacebookGroup { get; set; }
    public string ScopeKey { get; set; } = "";
    public string? IdempotencyKey { get; set; }
    public string CriteriaJson { get; set; } = "";
    public int RequestedLimit { get; set; }

    // Provider tracking and retry data.
    public string? ApifyRunId { get; set; }
    public string? RawDataKey { get; set; }
    public string ProcessingResultsJson { get; set; } = "{}";

    // Lifecycle.
    public string Status { get; set; } = ScrapeRunStatus.Pending;
    public string? Message { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    // Processing totals.
    public int FetchedCount { get; set; }
    public int InsertedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int UnchangedCount { get; set; }
    public int RejectedCount { get; set; }
    public int FailedCount { get; set; }

    // Why the run stopped, and Vieclam24h read statistics (JSON).
    public string? StopReason { get; set; }
    public string? ReadStatsJson { get; set; }
}
