namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>Receipt outcomes for a scraped item. "failed" and "failed:*" are not terminal outcomes.</summary>
public static class ScrapeOutcomes
{
    public const string Inserted = "inserted";
    public const string Updated = "updated";
    public const string Unchanged = "unchanged";
    public const string Rejected = "rejected";
    public const string OutsideSearch = "outside_search";
    public const string OutsideWindow = "outside_window";
    public const string TooOld = "too_old";
    public const string OutsideExperience = "outside_experience";
    public const string Expired = "expired";
    public const string NotNeeded = "not_needed";

    public static bool IsMatching(string? outcome) =>
        outcome is Inserted or Updated or Unchanged;

    public static bool IsTerminal(string? outcome) =>
        outcome is Inserted or Updated or Unchanged or Rejected or OutsideSearch or OutsideWindow
            or TooOld or OutsideExperience or Expired or NotNeeded;
}
