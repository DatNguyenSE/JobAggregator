namespace JobAggregator.BusinessLogic.DTOs;

/// <summary>One scrape run in the usage history. <paramref name="UsedGroupSlot"/> is true when the run consumed a daily Facebook group slot.</summary>
public sealed record UsageRunItem(Guid Id, string Platform, string? GroupName, string? Keyword, string? Location,
    DateTime CreatedAt, string Status, int RequestedLimit, int FetchedCount, int InsertedCount, int UpdatedCount,
    bool UsedGroupSlot, int MatchedCount = 0, string? StopReason = null);

/// <summary>Runs of one Vietnam-time calendar day (<paramref name="Date"/> is yyyy-MM-dd).</summary>
public sealed record UsageDay(string Date, int GroupSlotsUsed, int NewJobs, int UpdatedJobs,
    IReadOnlyList<UsageRunItem> Runs);

public sealed record UsageResponse(IReadOnlyList<UsageDay> Days);