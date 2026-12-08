namespace JobAggregator.BusinessLogic.Services.Scraping;

public static class FreshnessPolicy
{
    public const int DefaultDays = 20, MinDays = 1, MaxDays = 90;
    public const int DefaultMaxPostAgeDays = 90, MinMaxPostAgeDays = 1, MaxMaxPostAgeDays = 365;
    public const string ChronologicalOrder = "CHRONOLOGICAL";

    public static bool IsValidDays(int? days) =>
        days is null || (days >= MinDays && days <= MaxDays);

    public static DateTime? CutoffFor(bool isFeedMode, string? sortOrder, int? days, DateTime nowUtc) =>
        isFeedMode && sortOrder == ChronologicalOrder
            ? nowUtc.AddDays(-(days ?? DefaultDays))
            : null;

    public static bool IsValidMaxPostAge(int days) =>
        days >= MinMaxPostAgeDays && days <= MaxMaxPostAgeDays;

    public static DateTime MaxAgeCutoffFor(DateTime nowUtc, int maxPostAgeDays) =>
        nowUtc.AddDays(-maxPostAgeDays);
}
