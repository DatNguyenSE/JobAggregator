using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Accounts;

/// <summary>A linked sign-in: the subject of the primary account it acts as, and whether either side is suspended.</summary>
public sealed record LinkedSignIn(string PrimarySub, bool Suspended);

/// <summary>
/// Which account a signed-in subject acts as, and whether that account may still be used. The API asks this on
/// every request, before any endpoint runs: a token only proves who the caller is, the database says whether the
/// account is still allowed in.
/// </summary>
public interface IAccountAccessService
{
    /// <summary>The primary account a linked Google sign-in acts as, or null when the sign-in is not linked.</summary>
    Task<LinkedSignIn?> FindLinkAsync(string sub, CancellationToken ct);

    /// <summary>True when the account of this sign-in exists and is not active.</summary>
    Task<bool> IsSuspendedAsync(string sub, CancellationToken ct);

    /// <summary>True when this account has a linked Google sign-in.</summary>
    Task<bool> HasGoogleLinkAsync(string sub, CancellationToken ct);
}

/// <inheritdoc cref="IAccountAccessService"/>
public sealed class AccountAccessService(IAccountRepository accounts) : IAccountAccessService
{
    /// <summary>
    /// The link of a Google sign-in to its primary account, or null for a sign-in that is not linked. The link is
    /// suspended when the primary account or the Google sign-in's own account is not active.
    /// </summary>
    public async Task<LinkedSignIn?> FindLinkAsync(string sub, CancellationToken ct)
    {
        var link = await accounts.FindIdentityAsync(sub, ct);
        if (link == null) return null;
        var target = await accounts.FindByIdAsync(link.AppUserId, ct)
            ?? throw new InvalidOperationException("The account of a linked sign-in is missing.");
        var suspended = target.Status != AppUserStatus.Active || await accounts.IsInactiveAsync(sub, ct);
        return new LinkedSignIn(target.CognitoSub, suspended);
    }

    /// <summary>True when the subject has an account that is not active. A subject without an account yet is let through.</summary>
    public Task<bool> IsSuspendedAsync(string sub, CancellationToken ct) => accounts.IsInactiveAsync(sub, ct);

    /// <summary>Whether a Google sign-in is linked to the caller's account.</summary>
    public async Task<bool> HasGoogleLinkAsync(string sub, CancellationToken ct)
    {
        var user = await accounts.FindBySubAsync(sub, ct);
        return user != null && await accounts.HasLinkedSignInsAsync(user.Id, ct);
    }
}
