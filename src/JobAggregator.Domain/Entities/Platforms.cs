namespace JobAggregator.Domain.Entities;

/// <summary>
/// The job sources. <see cref="JobPost.Platform"/>, <see cref="ScrapeRun.Platform"/> and
/// <see cref="NonJobVerdict.Platform"/> hold these exact lower-case values (a check constraint on each table
/// refuses anything else), so queries compare the column as it is and can use its index.
/// </summary>
public static class Platforms
{
    public const string Facebook = "facebook";
    public const string Vieclam24h = "vieclam24h";

    /// <summary>Stored-job searches only: every source at once.</summary>
    public const string All = "all";

    /// <summary>A job whose source was not stated (old imports).</summary>
    public const string Unknown = "unknown";

    /// <summary>SQL of the check constraint: the stored name is lower case.</summary>
    public const string LowercaseCheckSql = "\"Platform\" = lower(\"Platform\")";

    public static bool IsKnown(string? platform) => platform is Facebook or Vieclam24h;

    /// <summary>The form a source name is stored in: trimmed and lower case, or <see cref="Unknown"/> when blank.</summary>
    public static string Normalize(string? platform) =>
        string.IsNullOrWhiteSpace(platform) ? Unknown : platform.Trim().ToLowerInvariant();
}
