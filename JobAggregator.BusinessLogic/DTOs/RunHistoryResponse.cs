namespace JobAggregator.BusinessLogic.DTOs;

public sealed record RunHistoryResponse(IReadOnlyList<RunHistoryItem> Runs, int Page, bool HasMore);

public sealed class RunHistoryItem
{
    public Guid Id { get; set; }
    public string Platform { get; set; } = "";
    public string? GroupName { get; set; }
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
