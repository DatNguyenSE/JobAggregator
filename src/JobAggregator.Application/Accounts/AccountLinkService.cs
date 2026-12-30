using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Accounts;

public enum LinkStart
{
    Started,
    /// <summary>The email login could not be proven recent enough.</summary>
    LoginTooOld,
    /// <summary>The caller has no active account.</summary>
    AccountInactive,
    /// <summary>The account already has a Google sign-in.</summary>
    AlreadyLinked
}

public sealed record LinkStartResult(LinkStart Status, string? Ticket = null, DateTime? ExpiresAt = null);

public enum LinkComplete
{
    Linked,
    /// <summary>The ticket does not have the shape of a ticket.</summary>
    InvalidTicket,
    /// <summary>No request has this ticket, or it ran out.</summary>
    TicketExpired,
    /// <summary>The caller may not complete this link (same account, suspended, an administrator, or another ticket holder).</summary>
    NotAllowed,
    /// <summary>The Google account was already used on its own; accounts with data are never merged (AUTH-05).</summary>
    GoogleAccountInUse,
    /// <summary>One of the two sides is already linked.</summary>
    AlreadyLinked,
    /// <summary>The Google login could not be proven newer than the ticket.</summary>
    LoginTooOld
}

/// <summary>
/// Linking a Google sign-in to an email account (AUTH-04, AUTH-05). Both sides must prove a fresh login: the
/// email account starts the link and gets a single-use ticket, then the Google session completes it with that
/// ticket. A Google account that already has data of its own is never merged.
/// </summary>
public interface IAccountLinkService
{
    /// <summary>Starts linking a Google sign-in to the caller's email account: a short-lived, single-use ticket.</summary>
    Task<LinkStartResult> StartAsync(string sub, string? idToken, CancellationToken ct);

    /// <summary>Links the calling Google sign-in to the account that issued the ticket.</summary>
    Task<LinkComplete> CompleteAsync(string googleSub, bool callerIsAdmin, string? ticket, string? idToken, CancellationToken ct);
}

/// <inheritdoc cref="IAccountLinkService"/>
public sealed class AccountLinkService(IAccountRepository accounts, IAdminAuditRepository audits, IUnitOfWork unitOfWork,
    ILoginProofValidator proofs) : IAccountLinkService
{
    /// <summary>How long a link ticket can be used, and how recent the email login that requests it must be.</summary>
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(5);
    /// <summary>The Google login may have happened this long before the ticket was created (clock differences).</summary>
    private static readonly TimeSpan ProofClockTolerance = TimeSpan.FromSeconds(30);
    /// <summary>Bytes of randomness in a ticket; it travels as hexadecimal text, two characters per byte.</summary>
    private const int TicketBytes = 32;

    /// <summary>Step 1, called by the email account: proves a recent password login and issues the ticket.</summary>
    /// <param name="sub">The subject the caller really signed in with.</param>
    public async Task<LinkStartResult> StartAsync(string sub, string? idToken, CancellationToken ct)
    {
        if (!await proofs.IsValidAsync(idToken ?? "", sub, google: false, DateTime.UtcNow - TicketLifetime, ct))
            return new LinkStartResult(LinkStart.LoginTooOld);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        await tx.LockScrapeOwnershipAsync(ct);
        var user = await accounts.FindActiveBySubForUpdateAsync(sub, ct);
        if (user == null) return new LinkStartResult(LinkStart.AccountInactive);
        if (await accounts.LinkExistsAsync(sub, user.Id, ct))
            return new LinkStartResult(LinkStart.AlreadyLinked);

        var now = DateTime.UtcNow;
        // Expired requests and prior pending attempts cannot accumulate or remain usable.
        await accounts.DeleteStaleLinkRequestsAsync(user.Id, now, ct);
        // Only the hash is stored: a database reader cannot use a pending ticket.
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(TicketBytes));
        var expiresAt = now + TicketLifetime;
        accounts.AddLinkRequest(new AccountLinkRequest
        {
            TicketHash = Hash(ticket), AppUserId = user.Id, CreatedAt = now, ExpiresAt = expiresAt
        });
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new LinkStartResult(LinkStart.Started, ticket, expiresAt);
    }

    /// <summary>Step 2, called by the Google session: proves a fresh Google login and attaches it to the ticket's account.</summary>
    /// <param name="googleSub">The subject the caller really signed in with.</param>
    public async Task<LinkComplete> CompleteAsync(string googleSub, bool callerIsAdmin, string? ticket, string? idToken,
        CancellationToken ct)
    {
        if (ticket == null || ticket.Length != TicketBytes * 2 || !ticket.All(Uri.IsHexDigit))
            return LinkComplete.InvalidTicket;

        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        // Same lock as scrape creation: ownership cannot move midway through a new run.
        await tx.LockScrapeOwnershipAsync(ct);
        var hash = Hash(ticket);
        var request = await accounts.FindLinkRequestForUpdateAsync(hash, ct);
        if (request == null || request.ExpiresAt <= DateTime.UtcNow) return LinkComplete.TicketExpired;

        var target = await accounts.FindByIdForUpdateAsync(request.AppUserId, ct)
            ?? throw new InvalidOperationException("The account of the link request is missing.");
        if (target.Status != AppUserStatus.Active || target.CognitoSub == googleSub) return LinkComplete.NotAllowed;
        var source = await accounts.FindBySubForUpdateAsync(googleSub, ct);
        if (source?.Status == AppUserStatus.Suspended || callerIsAdmin) return LinkComplete.NotAllowed;

        // Checked before the login proof, so the user gets the reason that actually blocks the link.
        if (await accounts.HasOwnDataAsync(googleSub, source?.Id, ct)) return LinkComplete.GoogleAccountInUse;
        if (await accounts.LinkExistsAsync(googleSub, target.Id, ct))
            return LinkComplete.AlreadyLinked;

        // The Google login must be newer than the ticket: the user really signed in to authorize this link.
        if (!await proofs.IsValidAsync(idToken ?? "", googleSub, google: true, request.CreatedAt - ProofClockTolerance, ct))
            return LinkComplete.LoginTooOld;

        // A ticket is used once. The same Google account repeating the request gets the same answer.
        if (request.CompletedBySub != null)
            return request.CompletedBySub == googleSub ? LinkComplete.Linked : LinkComplete.NotAllowed;

        if (source != null) await tx.LockAccountAsync(source.Id, ct);
        accounts.AddIdentity(new AccountIdentity { CognitoSub = googleSub, AppUserId = target.Id });
        request.CompletedBySub = googleSub;
        audits.Add(new AdminAudit
        {
            ActorSub = googleSub, Action = "account.google.link", Target = target.Id.ToString(),
            Reason = "Người dùng xác thực tài khoản email và Google, xác nhận liên kết.",
            BeforeJson = "{}", AfterJson = JsonSerializer.Serialize(new { provider = "Google", sourceSub = googleSub })
        });
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return LinkComplete.Linked;
    }

    /// <summary>
    /// True when the Google account was already used on its own: runs, a plan, quota usage, a filled-in profile,
    /// links or audit entries. Such an account is not merged into another one (AUTH-05).
    /// </summary>


    private static string Hash(string ticket) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)));
}
