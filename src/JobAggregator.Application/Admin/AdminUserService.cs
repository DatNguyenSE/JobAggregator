using System.Text.Json;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using JobAggregator.Application.Accounts;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Admin;

public sealed record SubscriptionSummary(string PlanCode, DateTime? ExpiresAt, int Version);

/// <summary>An account as the administration screens show it. The email is for display only.</summary>
public sealed record AdminUser(Guid Id, string? DisplayName, string CognitoSub, AppUserStatus Status,
    SubscriptionSummary? Subscription, StatusSyncView StatusSync, string? Email = null);

public sealed record AdminUsersPage(IReadOnlyList<AdminUser> Users, int Page, bool HasMore);

public enum StatusChange
{
    Changed,
    /// <summary>The status is not Active or Suspended, or the reason is missing.</summary>
    Invalid,
    NotFound,
    /// <summary>An administrator cannot change their own status.</summary>
    OwnAccount,
    /// <summary>The account is an administrator.</summary>
    ProtectedAdmin,
    /// <summary>The identity provider could not say whether the account is an administrator; nothing was changed.</summary>
    ProtectionCheckUnavailable
}

public sealed record StatusChangeResult(StatusChange Outcome, AdminUser? User = null);

public enum SubscriptionChange
{
    Changed,
    /// <summary>The plan, the version or the reason is wrong.</summary>
    Invalid,
    /// <summary>Pro needs an expiry that is a UTC instant in the future.</summary>
    InvalidExpiry,
    NotFound,
    /// <summary>A linked Google sign-in uses the plan of its primary account.</summary>
    LinkedAccount,
    /// <summary>The subscription changed since the client read it.</summary>
    Stale
}

public sealed record SubscriptionChangeResult(SubscriptionChange Outcome, UserSubscription? Subscription = null);

/// <summary>
/// Administration of accounts: the user list, suspending and reactivating an account, and granting or removing
/// Pro. Every change needs a reason and is written to <see cref="AdminAudit"/> in the same transaction, with the
/// values before and after.
/// </summary>
public interface IAdminUserService
{
    /// <summary>One page of primary accounts, newest first, with their plan and status mirroring.</summary>
    Task<AdminUsersPage> ListAsync(int page, CancellationToken ct);

    /// <summary>Suspends or reactivates an account, with a reason written to the audit log.</summary>
    Task<StatusChangeResult> ChangeStatusAsync(Guid id, string actorSub, string? requestedStatus, string? reason, CancellationToken ct);

    /// <summary>Mirrors the account's status to the sign-in provider again, after an earlier attempt failed.</summary>
    Task<StatusSyncView?> RetryStatusSyncAsync(Guid id, CancellationToken ct);

    /// <summary>Grants, extends or removes Pro, guarded by the subscription's version, with a reason.</summary>
    Task<SubscriptionChangeResult> ChangeSubscriptionAsync(Guid id, string actorSub, string? plan, DateTime? expiresAt,
        int version, string? reason, CancellationToken ct);
}

/// <inheritdoc cref="IAdminUserService"/>
public sealed class AdminUserService(IAccountRepository accounts, IAdminAuditRepository audits, IUnitOfWork unitOfWork,
    IIdentityDirectory directory, IdentityStatusSync sync, ILogger<AdminUserService>? logger = null) : IAdminUserService
{
    private readonly ILogger _logger = logger ?? NullLogger<AdminUserService>.Instance;

    /// <summary>
    /// Accounts, newest first. A linked Google sign-in is not listed on its own: it acts as its primary account.
    /// </summary>
    public async Task<AdminUsersPage> ListAsync(int page, CancellationToken ct)
    {
        var number = ListPaging.Clamp(page);
        // One extra row tells whether a next page exists.
        var rows = await accounts.ListPrimaryAccountsAsync((number - 1) * ListPaging.PageSize, ListPaging.PageSize + 1, ct);
        var shown = rows.Take(ListPaging.PageSize).ToList();
        var emails = await directory.ReadEmailsAsync(shown.Select(u => u.CognitoSub), ct);
        var syncByUser = await sync.LoadAsync(shown.Select(u => u.Id), ct);

        var users = shown.Select(u => new AdminUser(u.Id, u.DisplayName, u.CognitoSub, u.Status,
            u.Subscription,
            syncByUser.GetValueOrDefault(u.Id, StatusSyncView.Synced),
            emails.GetValueOrDefault(u.CognitoSub))).ToList();
        return new AdminUsersPage(users, number, rows.Count > ListPaging.PageSize);
    }

    /// <summary>
    /// Suspends or reactivates an account. The database status is what the API enforces on every request, so it
    /// is saved first, in a short transaction. The identity provider is asked before that transaction whether the
    /// account is an administrator, and told after it about the new status, per sign-in; each outcome is recorded
    /// so a failed one can be retried (<see cref="IdentityStatusSync"/>).
    /// An administrator cannot change their own status or that of another administrator.
    /// </summary>
    public async Task<StatusChangeResult> ChangeStatusAsync(Guid id, string actorSub, string? requestedStatus, string? reason,
        CancellationToken ct)
    {
        if (!Enum.TryParse<AppUserStatus>(requestedStatus, out var status) || !Enum.IsDefined(status) ||
            requestedStatus != status.ToString() || !AdminAuditLog.IsValidReason(reason))
            return new StatusChangeResult(StatusChange.Invalid);

        var account = await accounts.FindByIdAsync(id, ct);
        if (account == null) return new StatusChangeResult(StatusChange.NotFound);
        if (account.CognitoSub == actorSub) return new StatusChangeResult(StatusChange.OwnAccount);

        directory.EnsureConfigured();
        var identities = await accounts.LinkedSignInsAsync(id, ct);
        identities.Add(account.CognitoSub);

        foreach (var identitySub in identities)
        {
            try
            {
                if (await directory.IsAdministratorAsync(identitySub, ct))
                    return new StatusChangeResult(StatusChange.ProtectedAdmin);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                // Without an answer from the provider the account might be an administrator: refuse rather than guess.
                _logger.LogWarning(error,
                    "Could not read the administrator group of account {AppUserId}; the status change was refused", id);
                return new StatusChangeResult(StatusChange.ProtectionCheckUnavailable);
            }
        }

        AppUser target;
        await using (var tx = await unitOfWork.BeginTransactionAsync(ct))
        {
            await tx.LockAccountAsync(id, ct);
            var stored = await accounts.FindByIdForUpdateAsync(id, ct);
            if (stored == null) return new StatusChangeResult(StatusChange.NotFound);
            target = stored;

            var before = JsonSerializer.Serialize(new { status = target.Status.ToString() });
            target.Status = status;
            target.UpdatedAt = DateTime.UtcNow;
            var after = JsonSerializer.Serialize(new { status = target.Status.ToString() });
            audits.Add(AdminAuditLog.Entry(actorSub, "account.status.update", id.ToString(), reason!, before, after));
            await unitOfWork.SaveChangesAsync(ct);
            // Until the provider answers, each sign-in counts as not told: a request that dies here is visible.
            await sync.MarkPendingAsync(id, identities, status, ct);
            await tx.CommitAsync(ct);
        }

        // A failure on one sign-in does not fail the request or hide the outcome of the others: the status is
        // already saved, and an administrator sees and retries what is missing.
        await sync.MirrorAsync(id, identities, ct);

        var subscription = await accounts.FindSubscriptionAsync(id, ct);
        return new StatusChangeResult(StatusChange.Changed, new AdminUser(target.Id, target.DisplayName, target.CognitoSub,
            target.Status,
            subscription is null ? null : new SubscriptionSummary(subscription.PlanCode, subscription.ExpiresAt, subscription.Version),
            await sync.LoadOneAsync(id, ct)));
    }

    /// <summary>
    /// Tells the identity provider again about the sign-ins it has not caught up on. A success already recorded
    /// is never sent again, and the database status (set by the original request) is not changed here.
    /// Returns null when the account does not exist.
    /// </summary>
    public async Task<StatusSyncView?> RetryStatusSyncAsync(Guid id, CancellationToken ct)
    {
        directory.EnsureConfigured();
        if (!await accounts.ExistsAsync(id, ct)) return null;

        var failing = await sync.FailingIdentitiesAsync(id, ct);
        if (failing.Count > 0) await sync.MirrorAsync(id, failing, ct);
        return await sync.LoadOneAsync(id, ct);
    }

    /// <summary>
    /// Grants or removes Pro. The client sends the version it last read; a different stored version means someone
    /// else changed the subscription meanwhile, and nothing is written.
    /// </summary>
    public async Task<SubscriptionChangeResult> ChangeSubscriptionAsync(Guid id, string actorSub, string? plan,
        DateTime? expiresAt, int version, string? reason, CancellationToken ct)
    {
        if (!PlanCodes.IsKnown(plan) || !AdminAuditLog.IsValidReason(reason) || version < 0)
            return new SubscriptionChangeResult(SubscriptionChange.Invalid);
        var pro = plan == PlanCodes.Pro;
        if (pro && (expiresAt is null || expiresAt.Value.Kind != DateTimeKind.Utc || expiresAt <= DateTime.UtcNow))
            return new SubscriptionChangeResult(SubscriptionChange.InvalidExpiry);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        await tx.LockAccountAsync(id, ct);
        if (!await accounts.ExistsAsync(id, ct)) return new SubscriptionChangeResult(SubscriptionChange.NotFound);
        // A linked Google sign-in uses the plan of its primary account; a plan of its own would never apply.
        if (await accounts.IsLinkedAccountAsync(id, ct))
            return new SubscriptionChangeResult(SubscriptionChange.LinkedAccount);

        var row = await accounts.FindSubscriptionForUpdateAsync(id, ct);
        if ((row?.Version ?? 0) != version) return new SubscriptionChangeResult(SubscriptionChange.Stale);

        var before = JsonSerializer.Serialize(row);
        if (row == null)
        {
            row = new UserSubscription { AppUserId = id, Version = 0 };
            accounts.AddSubscription(row);
        }
        row.PlanCode = plan!;
        row.ExpiresAt = pro ? expiresAt : null;
        row.Version++;
        row.UpdatedAt = DateTime.UtcNow;
        audits.Add(AdminAuditLog.Entry(actorSub, "subscription.update", id.ToString(), reason!, before,
            JsonSerializer.Serialize(row)));
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new SubscriptionChangeResult(SubscriptionChange.Changed, row);
    }
}
