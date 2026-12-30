using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Accounts;

/// <summary>
/// What an administrator sees about telling the identity provider an account's status: "Synced", or "Failed"
/// with the most recent failure among the account's sign-ins.
/// </summary>
public sealed record StatusSyncView(string State, string? DesiredStatus, string? UpdatedAt, string? ErrorCode, string? Message)
{
    public static readonly StatusSyncView Synced = new(nameof(IdentitySyncStatus.Synced), null, null, null, null);

    /// <summary>Whether a sign-in still has to be told, so another attempt makes sense.</summary>
    public bool HasFailed() => State == nameof(IdentitySyncStatus.Failed);
}

/// <summary>
/// Mirrors an account's Active or Suspended status onto its sign-ins at the identity provider (the primary one and
/// a linked Google sign-in) and keeps the outcome per sign-in in <see cref="IdentitySyncState"/>.
/// The database status is what the API enforces on every request. The provider is told afterwards, outside any
/// database transaction, so a slow or failing provider never holds a transaction open and never undoes a status
/// that was already saved. A sign-in that could not be told stays "Failed" and can be retried.
/// </summary>
public sealed class IdentityStatusSync(IAccountRepository accounts, IIdentityDirectory directory)
{
    /// <summary>Error code of a sign-in whose new status was saved but has not reached the provider yet.</summary>
    public const string NotAppliedCode = "NotApplied";
    private const string NotAppliedMessage = "The status was saved; this sign-in has not been told yet.";

    /// <summary>How often a status that changed while it was being sent is sent again before giving up.</summary>
    private const int MaxPasses = 3;

    // Column sizes of IdentitySyncStates (IdentitySyncStateConfiguration).
    private const int MaxErrorCodeLength = 100;
    private const int MaxMessageLength = 500;

    /// <summary>
    /// Records that these sign-ins still have to be told about <paramref name="desired"/>. Called inside the
    /// transaction that saves the status: if the request dies before the provider is reached, the account shows
    /// "Failed" and an administrator can retry, instead of looking synced.
    /// </summary>
    public async Task MarkPendingAsync(Guid appUserId, IEnumerable<string> identities, AppUserStatus desired, CancellationToken ct)
    {
        var pending = new IdentityError(NotAppliedCode, NotAppliedMessage);
        var now = DateTime.UtcNow;
        foreach (var identitySub in identities)
            await RecordAsync(appUserId, identitySub, desired, pending, now, ct);
    }

    /// <summary>
    /// Tells the provider the account's stored status for each of the given sign-ins and records each outcome.
    /// A failure on one sign-in does not stop the others. No lock is held while the provider is called, so the
    /// stored status is read again afterwards: if another administrator changed it meanwhile, the newer status
    /// is sent too, and the provider ends on the status the database holds.
    /// </summary>
    public async Task MirrorAsync(Guid appUserId, IReadOnlyCollection<string> identities, CancellationToken ct)
    {
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            if (await StoredStatusAsync(appUserId, ct) is not { } status) return;
            var now = DateTime.UtcNow;
            foreach (var identitySub in identities)
            {
                var error = await directory.SetEnabledAsync(identitySub, enabled: status != AppUserStatus.Suspended, ct);
                await RecordAsync(appUserId, identitySub, status, error, now, ct);
            }
            if (await StoredStatusAsync(appUserId, ct) == status) return;
        }
        // The status kept changing while it was being sent: leave the sign-ins marked for a retry.
        if (await StoredStatusAsync(appUserId, ct) is { } latest)
            await MarkPendingAsync(appUserId, identities, latest, ct);
    }

    /// <summary>The sign-ins of an account whose last attempt failed or has not happened yet.</summary>
    public async Task<List<string>> FailingIdentitiesAsync(Guid appUserId, CancellationToken ct) =>
        (await accounts.SyncStatesAsync([appUserId], ct))
            .Where(s => s.Status == IdentitySyncStatus.Failed).Select(s => s.CognitoSub).ToList();

    /// <summary>Worst case across one account's sign-ins: any failure makes the whole account "Failed".</summary>
    public async Task<StatusSyncView> LoadOneAsync(Guid appUserId, CancellationToken ct)
    {
        var rows = await accounts.SyncStatesAsync([appUserId], ct);
        return Summarize(rows);
    }

    /// <summary>The same view for several accounts at once. An account without a row is not in the result.</summary>
    public async Task<Dictionary<Guid, StatusSyncView>> LoadAsync(IEnumerable<Guid> appUserIds, CancellationToken ct)
    {
        var ids = appUserIds.ToList();
        var rows = await accounts.SyncStatesAsync(ids, ct);
        return rows.GroupBy(s => s.AppUserId).ToDictionary(g => g.Key, g => Summarize(g.ToList()));
    }

    private static StatusSyncView Summarize(List<IdentitySyncState> rows)
    {
        var failed = rows.Where(r => r.Status == IdentitySyncStatus.Failed).ToList();
        if (failed.Count == 0) return StatusSyncView.Synced;
        var worst = failed.OrderByDescending(r => r.UpdatedAt).First();
        return new StatusSyncView(nameof(IdentitySyncStatus.Failed), worst.DesiredStatus, worst.UpdatedAt.ToString("O"),
            worst.ErrorCode, worst.Message);
    }

    private Task<AppUserStatus?> StoredStatusAsync(Guid appUserId, CancellationToken ct) => accounts.StatusOfAsync(appUserId, ct);

    /// <summary>
    /// Writes the outcome for one sign-in. A single upsert, so two requests recording the same sign-in at once
    /// cannot collide; the later one wins.
    /// </summary>
    private Task RecordAsync(Guid appUserId, string identitySub, AppUserStatus desired, IdentityError? error, DateTime now,
        CancellationToken ct)
    {
        return accounts.RecordIdentitySyncAsync(new IdentitySyncState
        {
            CognitoSub = identitySub, AppUserId = appUserId,
            Status = error is null ? IdentitySyncStatus.Synced : IdentitySyncStatus.Failed,
            DesiredStatus = desired.ToString(),
            ErrorCode = Shorten(error?.Code, MaxErrorCodeLength),
            Message = Shorten(error?.Message, MaxMessageLength),
            UpdatedAt = now
        }, ct);
    }

    private static string? Shorten(string? value, int max) => value is { } text && text.Length > max ? text[..max] : value;
}
