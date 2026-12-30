using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace JobAggregator.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL advisory locks taken inside a transaction and released when it commits or rolls back. They make a
/// "check, then write" sequence atomic across every API instance without locking table rows.
/// </summary>
public static class AdvisoryLocks
{
    // An arbitrary application-wide key. It only has to be the same everywhere this lock is taken.
    private const string ScrapeOwnershipSql = "SELECT pg_advisory_xact_lock(763412901)";

    /// <summary>
    /// One lock for everything that reads or moves who owns scrape runs: starting or retrying a run (quota check
    /// plus insert) and linking a Google sign-in to an account. Must be called inside a transaction.
    /// </summary>
    public static Task LockScrapeOwnershipAsync(this DatabaseFacade database, CancellationToken ct = default) =>
        database.ExecuteSqlRawAsync(ScrapeOwnershipSql, ct);

    /// <summary>Serializes the changes an administrator makes to one account. Must be called inside a transaction.</summary>
    public static Task LockAccountAsync(this DatabaseFacade database, Guid appUserId, CancellationToken ct = default)
    {
        var key = appUserId.ToString();
        return database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}
