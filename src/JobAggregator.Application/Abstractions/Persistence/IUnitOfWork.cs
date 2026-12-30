namespace JobAggregator.Application.Abstractions;

/// <summary>
/// Commits the changes a use case made, as one unit. The use case reads tracked entities through the
/// repositories, changes them, and calls <see cref="SaveChangesAsync"/> once. A use case that must check and write
/// atomically across API instances opens a transaction and takes one of its locks first. One unit of work, and
/// one set of repositories on it, exist per request or queue message.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Writes every pending change. Returns the number of rows written.</summary>
    /// <exception cref="ConcurrencyConflictException">A row changed since it was read (its version no longer matches).</exception>
    /// <exception cref="PersistenceException">The database refused the changes.</exception>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts a transaction. Changes saved before <see cref="IUnitOfWorkTransaction.CommitAsync"/> are rolled back if it is never called.</summary>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads a tracked entity again from the database, dropping its unsaved changes.</summary>
    Task ReloadAsync(object entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Holds a lock on one scrape run until the returned handle is disposed, outside any transaction. A queue can
    /// deliver the same message twice; the second worker waits here and then finds the run already finished.
    /// </summary>
    Task<IAsyncDisposable> AcquireRunLockAsync(Guid runId, CancellationToken cancellationToken = default);
}

/// <summary>A transaction of the unit of work, and the locks that only live as long as it does.</summary>
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// One lock for everything that reads or moves who owns scrape runs: starting or retrying a run (the quota and
    /// "one run at a time" checks) and linking accounts. Released when the transaction ends.
    /// </summary>
    Task LockScrapeOwnershipAsync(CancellationToken cancellationToken = default);

    /// <summary>A lock on one account, for changes to its status or plan. Released when the transaction ends.</summary>
    Task LockAccountAsync(Guid appUserId, CancellationToken cancellationToken = default);
}

/// <summary>A row was changed by someone else between reading it and saving it. The caller reports a stale edit.</summary>
public sealed class ConcurrencyConflictException(Exception innerException)
    : InvalidOperationException("The data changed since it was read.", innerException);

/// <summary>The database refused the changes (a constraint, a lost connection). Nothing of that save was written.</summary>
public sealed class PersistenceException(Exception innerException)
    : Exception("The changes could not be saved.", innerException);
