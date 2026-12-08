using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

public static class VerdictPolicy
{
    public const int VerdictLifetimeDays = 30;

    /// <summary>Store a verdict only when extraction succeeded and yielded no listing.</summary>
    public static bool ShouldStore(ExtractionAttempt attempt) => attempt.Succeeded && attempt.ListingCount == 0;

    /// <summary>Skip Bedrock when an unexpired verdict exists for the same content hash.</summary>
    public static bool ShouldSkipBedrock(NonJobVerdict? verdict, string hash, DateTime nowUtc) =>
        verdict != null && verdict.ContentHash == hash && verdict.ExpiresAt > nowUtc;

    public static DateTime ExpiryFor(DateTime nowUtc) => nowUtc.AddDays(VerdictLifetimeDays);
}
