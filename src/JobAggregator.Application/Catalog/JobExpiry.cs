using System.Globalization;
using System.Text.RegularExpressions;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Catalog;

/// <summary>Resolves when a job stops accepting applications.</summary>
public static partial class JobExpiry
{
    // A fixed offset (VietnamTime) avoids depending on tz data in the Lambda image.
    private static readonly TimeSpan VietnamOffset = VietnamTime.Offset;

    [GeneratedRegex(@"(?<!\d)(\d{4})-(\d{1,2})-(\d{1,2})(?!\d)")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"(?<!\d)(\d{1,2})\s*[/\-.]\s*(\d{1,2})(?:\s*[/\-.]\s*(\d{4}|\d{2}))?(?!\d)")]
    private static partial Regex DayMonthYear();

    /// <summary>
    /// A job with an explicit deadline keeps it. Otherwise the deadline is estimated as the posting date plus
    /// <paramref name="defaultDays"/> and flagged, so a later change of the setting can recalculate it.
    /// </summary>
    public static void Apply(JobPost job, int defaultDays)
    {
        if (job.ExpiresAt.HasValue)
        {
            job.ExpiresAt = DateTime.SpecifyKind(job.ExpiresAt.Value, DateTimeKind.Utc);
            job.ExpiryIsEstimated = false;
            return;
        }
        job.ExpiresAt = DateTime.SpecifyKind(job.PostedDate, DateTimeKind.Utc).AddDays(defaultDays);
        job.ExpiryIsEstimated = true;
    }

    /// <summary>Last second of the given calendar day in Vietnam, as UTC.</summary>
    public static DateTime EndOfVietnamDay(DateOnly date) =>
        DateTime.SpecifyKind(date.ToDateTime(new TimeOnly(23, 59, 59)) - VietnamOffset, DateTimeKind.Utc);

    /// <summary>Converts a Unix timestamp in seconds (as Vieclam24h provides) to UTC, or null when it is empty or invalid.</summary>
    public static DateTime? FromUnixSeconds(long seconds) =>
        seconds is > 0 and < 253_402_300_799
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : null;

    /// <summary>
    /// Reads a deadline a post states explicitly ("30/11/2026", "30/11", "2026-11-30").
    /// Without a year, the next occurrence on or after the posting date is used. Dates before the posting day
    /// or more than a year after it are treated as not stated.
    /// </summary>
    public static DateTime? ParseDeadline(string? text, DateTime postedUtc)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var posted = DateOnly.FromDateTime(postedUtc + VietnamOffset);
        DateOnly? date = null;

        var iso = IsoDate().Match(text);
        if (iso.Success)
        {
            date = Build(int.Parse(iso.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(iso.Groups[2].Value, CultureInfo.InvariantCulture),
                int.Parse(iso.Groups[3].Value, CultureInfo.InvariantCulture));
        }
        else
        {
            var match = DayMonthYear().Match(text);
            if (!match.Success) return null;
            var day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var month = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (match.Groups[3].Success)
            {
                var year = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                date = Build(year < 100 ? 2000 + year : year, month, day);
            }
            else
            {
                date = Build(posted.Year, month, day);
                if (date < posted) date = Build(posted.Year + 1, month, day);
            }
        }

        if (date is null || date < posted || date > posted.AddYears(1)) return null;
        return EndOfVietnamDay(date.Value);
    }

    private static DateOnly? Build(int year, int month, int day) =>
        year is >= 2000 and <= 2100 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new DateOnly(year, month, day)
            : null;
}
