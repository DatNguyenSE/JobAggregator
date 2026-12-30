using JobAggregator.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace JobAggregator.Infrastructure.Persistence;

/// <summary>
/// The unit of work on the request's <see cref="AppDbContext"/>, which every repository of the same scope shares.
/// EF Core's save errors become <see cref="ConcurrencyConflictException"/> and <see cref="PersistenceException"/>,
/// so the use cases never see EF.
/// </summary>
public sealed class EfUnitOfWork(AppDbContext db) : IUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw new ConcurrencyConflictException(error);
        }
        catch (DbUpdateException error)
        {
            throw new PersistenceException(error);
        }
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        new Transaction(db, await db.Database.BeginTransactionAsync(cancellationToken));

    public Task ReloadAsync(object entity, CancellationToken cancellationToken = default) =>
        db.Entry(entity).ReloadAsync(cancellationToken);

    public async Task<IAsyncDisposable> AcquireRunLockAsync(Guid runId, CancellationToken cancellationToken = default) =>
        await RunProcessingLock.AcquireAsync(db, runId, cancellationToken);

    /// <summary>A database transaction, with the advisory locks that end with it (<see cref="AdvisoryLocks"/>).</summary>
    private sealed class Transaction(AppDbContext db, IDbContextTransaction inner) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => inner.CommitAsync(cancellationToken);

        public Task LockScrapeOwnershipAsync(CancellationToken cancellationToken = default) =>
            db.Database.LockScrapeOwnershipAsync(cancellationToken);

        public Task LockAccountAsync(Guid appUserId, CancellationToken cancellationToken = default) =>
            db.Database.LockAccountAsync(appUserId, cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
