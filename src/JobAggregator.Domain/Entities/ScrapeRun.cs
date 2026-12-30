using System.Linq.Expressions;

namespace JobAggregator.Domain.Entities;

public class ScrapeRun
{
    // Request ownership and input.
    public Guid Id { get; set; }
    public string? OwnerId { get; set; }
    public string Platform { get; set; } = "";
    public Guid? FacebookGroupId { get; set; }
    public FacebookGroup? FacebookGroup { get; set; }
    public string? IdempotencyKey { get; set; }
    public string CriteriaJson { get; set; } = "";
    public int RequestedLimit { get; set; }

    // Provider tracking and retry data.
    public string? ApifyRunId { get; set; }
    public string? RawDataKey { get; set; }
    public string ProcessingResultsJson { get; set; } = "{}";
    /// <summary>How many times the owner used "Xử lý lại" on this run. Automatic continuations do not count.</summary>
    public int RetryCount { get; set; }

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

    // What the run cost. Null or zero when the source or the model reported nothing.
    /// <summary>What Apify charged for the run that read the Facebook group, in USD, as Apify reported it.</summary>
    public decimal? ApifyCostUsd { get; set; }
    /// <summary>Tokens the model read and wrote for this run, over every processing pass ("Xử lý lại" included).</summary>
    public int ModelInputTokens { get; set; }
    public int ModelOutputTokens { get; set; }

    /// <summary>
    /// Whether a run uses up the daily quotas of its owner: its requested jobs and its Facebook group slot. A run
    /// that failed before anything was read from its source (no raw data, nothing fetched) cost nothing and is given
    /// back. A run still in progress counts. Written as an expression so the database can apply it.
    /// </summary>
    public static readonly Expression<Func<ScrapeRun, bool>> CountsTowardQuota = run =>
        !(run.Status == ScrapeRunStatus.Failed && run.RawDataKey == null && run.FetchedCount == 0);
}
