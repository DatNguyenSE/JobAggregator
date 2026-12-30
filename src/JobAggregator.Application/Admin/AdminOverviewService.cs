using System.Globalization;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Admin;

/// <summary>
/// The numbers on the admin landing page: accounts, the outcome of recent runs and how many jobs each source
/// added per day. Everything is counted in the database; no row is loaded to be counted here.
/// </summary>
public interface IAdminOverviewService
{
    /// <summary>The overview of the last <paramref name="days"/> Vietnam-time days (1 to 90).</summary>
    Task<AdminOverview> GetAsync(int days, CancellationToken ct = default);
}

/// <inheritdoc cref="IAdminOverviewService"/>
public sealed class AdminOverviewService(IAccountRepository accounts, IScrapeRunRepository runs, IJobPostRepository jobs)
    : IAdminOverviewService
{
    public const int DefaultDays = 7;
    public const int MaxDays = 90;
    private const string DateFormat = "yyyy-MM-dd";

    public async Task<AdminOverview> GetAsync(int days, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 1, MaxDays);
        var now = DateTime.UtcNow;
        var firstDay = VietnamTime.Day(now).AddDays(-(days - 1));
        var since = VietnamTime.StartOfDayUtc(firstDay);

        // A linked Google sign-in acts as its primary account, so it is not counted as an account of its own
        // (the same rule as the admin user list). The three totals describe that same set of accounts.
        var (accountCount, activePro, suspended) = await accounts.CountPrimaryAccountsAsync(now, ct);
        var totals = new AdminAccountTotals(accountCount, activePro, suspended);

        var runsByStatus = await runs.CountByStatusSinceAsync(since, ct);
        int Runs(string status) => runsByStatus.GetValueOrDefault(status);
        var runTotals = new AdminRunTotals(runsByStatus.Values.Sum(), Runs(ScrapeRunStatus.Complete),
            Runs(ScrapeRunStatus.Partial), Runs(ScrapeRunStatus.Failed), ScrapeRunStatus.Active.Sum(Runs));

        // Grouped by the calendar day in Vietnam, not by the UTC day the timestamp is stored in.
        var newJobs = await jobs.NewJobsPerDayAsync(since, VietnamTime.TimeZoneId, ct);
        var counts = newJobs.ToDictionary(row => (row.Day, row.Platform), row => row.Count);
        // Every day of the period is returned, also the days without a new job.
        var daily = Enumerable.Range(0, days)
            .Select(offset => firstDay.AddDays(offset).ToString(DateFormat, CultureInfo.InvariantCulture))
            .Select(day => new AdminDailyJobs(day,
                counts.GetValueOrDefault((day, Platforms.Vieclam24h)),
                counts.GetValueOrDefault((day, Platforms.Facebook))))
            .ToArray();

        var cost = await runs.CostSinceAsync(since, ct);
        return new AdminOverview(days, totals, runTotals, daily,
            new AdminCostTotals(cost.ApifyUsd, cost.ModelInputTokens, cost.ModelOutputTokens));
    }
}
