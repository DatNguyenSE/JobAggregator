namespace JobAggregator.DataAccess.Entities;

/// <summary>Single-row table of admin-tunable catalog settings (always Id = 1).</summary>
public class CatalogSettings
{
    public const int SingletonId = 1;
    public const int DefaultExpiryDaysValue = 30;
    public const int MinExpiryDays = 1;
    public const int MaxExpiryDays = 365;
    public const int DefaultMaxPostAgeDaysValue = 90;
    public const int MinMaxPostAgeDays = 1;
    public const int MaxMaxPostAgeDays = 365;

    public int Id { get; set; } = SingletonId;

    /// <summary>Days after the posting date that a job without an explicit deadline is assumed to close.</summary>
    public int DefaultExpiryDays { get; set; } = DefaultExpiryDaysValue;

    /// <summary>Posts older than this many days are treated as too old by the scrape pipeline.</summary>
    public int MaxPostAgeDays { get; set; } = DefaultMaxPostAgeDaysValue;

    public int Version { get; set; } = 1;
    public DateTime UpdatedAt { get; set; }
}
