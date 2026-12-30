using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Accounts;

/// <summary>Rules of the Pro plan: who has it, and how the daily Facebook group quota is counted.</summary>
public static class ProAccess
{
    /// <summary>The quota day (Vietnam time) of a UTC instant.</summary>
    public static DateOnly Day(DateTime utc) => VietnamTime.Day(utc);

    /// <summary>The UTC instant the quota of that day resets: the next midnight in Vietnam.</summary>
    public static DateTime ResetAt(DateTime utc) => VietnamTime.StartOfDayUtc(Day(utc).AddDays(1));

    /// <summary>The quota day of a UTC instant, with the UTC instants it starts and ends.</summary>
    public static QuotaDay DayOf(DateTime utc)
    {
        var day = Day(utc);
        return new QuotaDay(day, VietnamTime.StartOfDayUtc(day), VietnamTime.StartOfDayUtc(day.AddDays(1)));
    }

    /// <summary>A run may ask for its jobs only while the day's total of its source stays within the limit.</summary>
    public static bool WithinDailyJobs(int used, int requested, int limit) => used + requested <= limit;

    /// <summary>Pro counts only while its expiry is in the future. A Pro row without an expiry is not active.</summary>
    public static bool Active(UserSubscription? subscription, DateTime utc) =>
        subscription?.PlanCode == PlanCodes.Pro && subscription.ExpiresAt > utc;

    /// <summary>A group already counted today shares its slot; a new group needs a free one.</summary>
    public static bool WithinGroups(bool alreadyUsed, int count, int limit) => alreadyUsed || count < limit;
}
