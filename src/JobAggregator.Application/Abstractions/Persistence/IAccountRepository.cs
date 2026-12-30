using JobAggregator.Application.Accounts;
using JobAggregator.Application.Admin;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Abstractions;

/// <summary>
/// The account aggregate: the account itself (<see cref="AppUser"/>), its linked sign-ins, its plan, its job-search
/// profile, the outcome of mirroring its status to the sign-in provider, and pending link requests.
/// <para>
/// Methods named <c>...ForUpdateAsync</c> return tracked entities: change them and call
/// <see cref="IUnitOfWork.SaveChangesAsync"/>. The other reads return detached copies. Methods that say they write
/// "at once" are single atomic statements that do not wait for the unit of work.
/// </para>
/// </summary>
public interface IAccountRepository
{
    // ---- The account ----

    Task<AppUser?> FindBySubAsync(string cognitoSub, CancellationToken ct = default);

    Task<AppUser?> FindBySubForUpdateAsync(string cognitoSub, CancellationToken ct = default);

    Task<AppUser?> FindActiveBySubForUpdateAsync(string cognitoSub, CancellationToken ct = default);

    Task<AppUser?> FindByIdAsync(Guid appUserId, CancellationToken ct = default);

    Task<AppUser?> FindByIdForUpdateAsync(Guid appUserId, CancellationToken ct = default);

    Task<bool> ExistsAsync(Guid appUserId, CancellationToken ct = default);

    void Add(AppUser user);

    /// <summary>The id of the active account of a sign-in, or null when there is none or it is not active.</summary>
    Task<Guid?> FindActiveIdAsync(string cognitoSub, CancellationToken ct = default);

    /// <summary>True when the account of this sign-in exists and is not active.</summary>
    Task<bool> IsInactiveAsync(string cognitoSub, CancellationToken ct = default);

    Task<AppUserStatus?> StatusOfAsync(Guid appUserId, CancellationToken ct = default);

    /// <summary>
    /// Creates the account of a sign-in, or fills in its email when it was still missing, at once. Never
    /// overwrites an email, and never touches an account that is not active.
    /// </summary>
    Task CreateOrCompleteAsync(string cognitoSub, string? email, DateTime now, CancellationToken ct = default);

    /// <summary>Records the sign-in time, at once.</summary>
    Task RecordSignInAsync(Guid appUserId, DateTime now, CancellationToken ct = default);

    /// <summary>Fills in the display name and avatar from the sign-in provider, at once; a stored value is kept.</summary>
    Task FillNameAndAvatarAsync(Guid appUserId, string? displayName, string? avatarUrl, CancellationToken ct = default);

    /// <summary>
    /// True when this sign-in was already used on its own: runs, a plan, quota usage, a filled-in profile, a
    /// linked sign-in or an audit entry. Such an account is never merged into another (AUTH-05).
    /// </summary>
    Task<bool> HasOwnDataAsync(string cognitoSub, Guid? appUserId, CancellationToken ct = default);

    /// <summary>
    /// One page of primary accounts (a linked Google sign-in is not an account of its own), newest first, with
    /// their plan. <paramref name="take"/> rows from <paramref name="skip"/>.
    /// </summary>
    Task<IReadOnlyList<AccountListRow>> ListPrimaryAccountsAsync(int skip, int take, CancellationToken ct = default);

    /// <summary>Primary accounts in total, with an active Pro plan at <paramref name="now"/>, and suspended.</summary>
    Task<(int Accounts, int ActivePro, int Suspended)> CountPrimaryAccountsAsync(DateTime now, CancellationToken ct = default);

    // ---- Linked sign-ins ----

    Task<AccountIdentity?> FindIdentityAsync(string cognitoSub, CancellationToken ct = default);

    /// <summary>True when this sign-in is a Google sign-in linked to another account.</summary>
    Task<bool> IsLinkedSignInAsync(string cognitoSub, CancellationToken ct = default);

    /// <summary>True when the account with this id is itself a linked sign-in of another account.</summary>
    Task<bool> IsLinkedAccountAsync(Guid appUserId, CancellationToken ct = default);

    Task<bool> HasLinkedSignInsAsync(Guid appUserId, CancellationToken ct = default);

    /// <summary>True when the sign-in is already linked somewhere, or the account already has a linked sign-in.</summary>
    Task<bool> LinkExistsAsync(string cognitoSub, Guid appUserId, CancellationToken ct = default);

    Task<List<string>> LinkedSignInsAsync(Guid appUserId, CancellationToken ct = default);

    void AddIdentity(AccountIdentity identity);

    // ---- Plan ----

    Task<UserSubscription?> FindSubscriptionAsync(Guid appUserId, CancellationToken ct = default);

    Task<UserSubscription?> FindSubscriptionForUpdateAsync(Guid appUserId, CancellationToken ct = default);

    void AddSubscription(UserSubscription subscription);

    // ---- Job-search profile ----

    Task<UserProfile?> FindProfileAsync(Guid appUserId, CancellationToken ct = default);

    Task<bool> HasProfileAsync(Guid appUserId, CancellationToken ct = default);

    /// <summary>Creates the empty job-search profile of an account if it has none, at once.</summary>
    Task EnsureProfileAsync(Guid appUserId, ProfileExample? example, DateTime now, CancellationToken ct = default);

    /// <summary>
    /// Saves the whole job-search profile, at once. With <paramref name="keepFullName"/> the stored full name is
    /// kept instead of <see cref="UserProfile.FullName"/>.
    /// </summary>
    Task SaveProfileAsync(UserProfile profile, bool keepFullName, CancellationToken ct = default);

    /// <summary>Saves only the full name (null clears it), creating the profile if needed, at once.</summary>
    Task SaveFullNameAsync(Guid appUserId, string? fullName, DateTime now, CancellationToken ct = default);

    // ---- Status mirrored to the sign-in provider ----

    Task<List<IdentitySyncState>> SyncStatesAsync(IReadOnlyCollection<Guid> appUserIds, CancellationToken ct = default);

    /// <summary>Writes the outcome of mirroring the status to one sign-in, at once; the later write wins.</summary>
    Task RecordIdentitySyncAsync(IdentitySyncState state, CancellationToken ct = default);

    // ---- Link requests ----

    /// <summary>Deletes expired link requests and the account's own unfinished ones, at once.</summary>
    Task DeleteStaleLinkRequestsAsync(Guid appUserId, DateTime now, CancellationToken ct = default);

    Task<AccountLinkRequest?> FindLinkRequestForUpdateAsync(string ticketHash, CancellationToken ct = default);

    void AddLinkRequest(AccountLinkRequest request);
}

/// <summary>One row of the administrators' account list.</summary>
public sealed record AccountListRow(Guid Id, string? DisplayName, string CognitoSub, AppUserStatus Status,
    SubscriptionSummary? Subscription);
