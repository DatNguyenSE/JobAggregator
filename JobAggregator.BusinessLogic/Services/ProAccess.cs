using JobAggregator.DataAccess.Entities;
namespace JobAggregator.BusinessLogic.Services;
public static class ProAccess
{
    public static DateOnly Day(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(7));
    public static DateTime ResetAt(DateTime utc) => DateTime.SpecifyKind(Day(utc).AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-7),DateTimeKind.Utc);
    public static bool Active(UserSubscription? subscription,DateTime utc) => subscription?.PlanCode == "Pro" && subscription.ExpiresAt > utc;
    public static bool WithinGroups(bool alreadyUsed,int count,int limit) => alreadyUsed || count < limit;
}
public sealed class ScrapeAccessException(string message) : Exception(message);
