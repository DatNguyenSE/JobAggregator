namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>Result of extracting a single post: whether extraction succeeded and how many listings it yielded.</summary>
public sealed record ExtractionAttempt(bool Succeeded, int ListingCount)
{
    public bool HasJob => Succeeded && ListingCount > 0;

    public static ExtractionAttempt Failed() => new(false, 0);
    public static ExtractionAttempt NoListing() => new(true, 0);
    public static ExtractionAttempt WithJob() => new(true, 1);
}
