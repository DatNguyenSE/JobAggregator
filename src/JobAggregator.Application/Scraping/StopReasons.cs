namespace JobAggregator.Application.Scraping;

/// <summary>Why a run stopped (<c>ScrapeRuns.StopReason</c>). The history and usage pages show these values.</summary>
public static class StopReasons
{
    /// <summary>The requested number of matching jobs was found.</summary>
    public const string TargetReached = "target_reached";

    /// <summary>The source had no more items to examine.</summary>
    public const string SourceExhausted = "source_exhausted";

    /// <summary>The run read as many source items as it is allowed to (ReadCap, or the page limit of Vieclam24h).</summary>
    public const string ReadCapReached = "read_cap_reached";

    /// <summary>The processing time budget ran out before the target was reached.</summary>
    public const string TimeLimitReached = "time_limit_reached";

    /// <summary>The run ended with an error.</summary>
    public const string Failed = "failed";
}
