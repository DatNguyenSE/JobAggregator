using JobAggregator.BusinessLogic.Services;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.UnitTests.Catalog;

public class ProAccessTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

    [Theory]
    // Quota days follow Vietnam time (UTC+7): 17:00 UTC is already the next day.
    [InlineData("2026-12-20T16:59:59Z", "2026-12-20")]
    [InlineData("2026-12-20T17:00:00Z", "2026-12-21")]
    [InlineData("2026-12-31T20:00:00Z", "2027-01-01")]
    public void Quota_day_uses_vietnam_time(string utc, string day) =>
        Assert.Equal(DateOnly.Parse(day), ProAccess.Day(DateTime.Parse(utc).ToUniversalTime()));

    [Fact]
    public void Quota_resets_at_vietnam_midnight()
    {
        var reset = ProAccess.ResetAt(new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc));

        Assert.Equal(new DateTime(2026, 12, 21, 17, 0, 0, DateTimeKind.Utc), reset);
        Assert.Equal(DateTimeKind.Utc, reset.Kind);
    }

    public static TheoryData<UserSubscription?, bool> Subscriptions => new()
    {
        { new UserSubscription { PlanCode = "Pro", ExpiresAt = Now.AddDays(1) }, true },
        { new UserSubscription { PlanCode = "Pro", ExpiresAt = Now }, false },
        { new UserSubscription { PlanCode = "Pro", ExpiresAt = Now.AddDays(-1) }, false },
        { new UserSubscription { PlanCode = "Pro", ExpiresAt = null }, false },
        { new UserSubscription { PlanCode = "Free", ExpiresAt = Now.AddDays(30) }, false },
        { null, false },
    };

    [Theory]
    [MemberData(nameof(Subscriptions))]
    public void Pro_is_active_only_before_it_expires(UserSubscription? subscription, bool active) =>
        Assert.Equal(active, ProAccess.Active(subscription, Now));

    [Theory]
    [InlineData(false, 3, 4, true)]
    [InlineData(false, 4, 4, false)]
    // Scraping a group already counted today shares that group's slot.
    [InlineData(true, 4, 4, true)]
    public void Group_quota(bool alreadyUsed, int count, int limit, bool allowed) =>
        Assert.Equal(allowed, ProAccess.WithinGroups(alreadyUsed, count, limit));
}
