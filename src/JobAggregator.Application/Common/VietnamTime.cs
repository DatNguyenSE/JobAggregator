namespace JobAggregator.Application.Common;

/// <summary>
/// Quotas, usage and daily limits are counted per calendar day in Vietnam (UTC+7, no daylight saving).
/// Timestamps stay in UTC; only the day boundaries move.
/// </summary>
public static class VietnamTime
{
    /// <summary>IANA name sent to clients so they can label the reset time.</summary>
    public const string TimeZoneId = "Asia/Ho_Chi_Minh";

    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    /// <summary>The Vietnam calendar day of a UTC instant.</summary>
    public static DateOnly Day(DateTime utc) => DateOnly.FromDateTime(utc + Offset);

    /// <summary>The UTC instant at which a Vietnam calendar day starts.</summary>
    public static DateTime StartOfDayUtc(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);
}
