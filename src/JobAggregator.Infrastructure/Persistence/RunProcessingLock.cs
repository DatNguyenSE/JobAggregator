using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence;

/// <summary>
/// A session-level PostgreSQL advisory lock on one run, held while it is processed. A queue can deliver the same
/// message twice; the second worker waits here and then finds the run already complete.
/// The lock belongs to the connection, so the connection stays open until the lock is released.
/// </summary>
internal sealed class RunProcessingLock : IAsyncDisposable
{
    private readonly AppDbContext _db;
    private readonly string _key;

    private RunProcessingLock(AppDbContext db, string key)
    {
        _db = db;
        _key = key;
    }

    public static async Task<RunProcessingLock> AcquireAsync(AppDbContext db, Guid runId, CancellationToken ct = default)
    {
        var key = "process:" + runId;
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_lock(hashtextextended({key}, 0))", ct);
        }
        catch (Exception)
        {
            await db.Database.CloseConnectionAsync();
            throw;
        }
        return new RunProcessingLock(db, key);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock(hashtextextended({_key}, 0))");
        }
        finally
        {
            await _db.Database.CloseConnectionAsync();
        }
    }
}
