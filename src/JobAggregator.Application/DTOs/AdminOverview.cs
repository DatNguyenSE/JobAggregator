namespace JobAggregator.Application.DTOs;

/// <summary>System-wide figures for the admin landing page, over the last <paramref name="Days"/> Vietnam-time days.</summary>
public sealed record AdminOverview(int Days, AdminAccountTotals Accounts, AdminRunTotals Runs,
    IReadOnlyList<AdminDailyJobs> Daily);

/// <summary>Accounts as of now. <paramref name="ActivePro"/> counts Pro subscriptions that have not expired.</summary>
public sealed record AdminAccountTotals(int Total, int ActivePro, int Suspended);

/// <summary>Scrape runs of every account that were started in the period, by how they ended.</summary>
public sealed record AdminRunTotals(int Total, int Complete, int Partial, int Failed, int Running);

/// <summary>Jobs stored for the first time on one day (<paramref name="Date"/> is yyyy-MM-dd), per source.</summary>
public sealed record AdminDailyJobs(string Date, int Vieclam24h, int Facebook);
