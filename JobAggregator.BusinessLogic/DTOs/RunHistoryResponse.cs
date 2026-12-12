namespace JobAggregator.BusinessLogic.DTOs;

public sealed record RunHistoryResponse(IReadOnlyList<RunHistoryItem> Runs, int Page, bool HasMore);

public sealed class RunHistoryItem
{
    public Guid Id { get; set; }
    public string Platform { get; set; } = "";
    public string? GroupName { get; set; }
    /// <summary>The search keyword and location the run was started with, read from its criteria (null when none).</summary>
    public string? Keyword { get; set; }
    public string? Location { get; set; }
    /// <summary>Raw criteria, only used to fill Keyword and Location; not sent to clients.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CriteriaJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string Status { get; set; } = "";
    public string? Message { get; set; }
    public int RequestedLimit { get; set; }
    public int FetchedCount { get; set; }
    public int InsertedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int FailedCount { get; set; }
    /// <summary>Inserted + updated + unchanged: jobs that matched the criteria.</summary>
    public int MatchedCount { get; set; }
    public string? StopReason { get; set; }
    public bool CanRetry { get; set; }
}
