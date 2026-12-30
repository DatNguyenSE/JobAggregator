using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Accounts;

/// <summary>The job-search profile a stand-in account starts with.</summary>
public sealed record ProfileExample(string Title, string Skills, int Months, string Province, string Shifts);

/// <summary>
/// A local stand-in account (development only). Its email comes from the token, and the identity provider is
/// never asked about it.
/// </summary>
public sealed record StandInAccount(string? Email, ProfileExample? Profile);

/// <summary>Who is signing in.</summary>
/// <param name="Sub">The subject that owns the caller's data.</param>
/// <param name="FirstGoogleSignIn">A Google sign-in that is not linked to an account yet.</param>
/// <param name="StandIn">Set for a development stand-in account only.</param>
public sealed record SignInCaller(string Sub, bool IsAdmin, bool FirstGoogleSignIn, StandInAccount? StandIn = null);

public enum SignInOutcome
{
    SignedIn,
    /// <summary>The account is suspended.</summary>
    AccountInactive,
    /// <summary>The identity provider could not be asked whether the Google email is already in use; nothing was created.</summary>
    AccountCheckUnavailable,
    /// <summary>The Google email belongs to a verified password account: the user must link instead (AUTH-03).</summary>
    GoogleLinkRequired
}

/// <summary>
/// The caller's plan limits today and how much of them is used. The day and its reset follow Vietnam time. The
/// daily job limits sum the jobs each run asked for, per source (QUOTA-07).
/// </summary>
public sealed record AccountLimits(int FacebookGroupLimit, int PostsPerRun, int GroupsUsed, DateTime ResetsAt,
    string ResetTimeZone, string Period, int FacebookJobsPerDay, int FacebookJobsUsed, int Vieclam24hJobsPerDay,
    int Vieclam24hJobsUsed);

/// <summary>What the app needs to know about the signed-in account: plan, limits, role and profile basics.</summary>
public sealed record CurrentAccount(string Plan, DateTime? ProExpiresAt, AccountLimits Limits, bool CanScrape, Guid Id,
    string? Email, string? DisplayName, string? AvatarUrl, string Status, string Role, DateTime CreatedAt,
    DateTime UpdatedAt, DateTime? LastLoginAt);

public sealed record SignInResult(SignInOutcome Outcome, CurrentAccount? Account = null);

/// <summary>
/// Signs the caller in to the app: the Angular app calls this right after the identity provider accepted the
/// login. Besides answering who the caller is (plan, limits, role), the first call creates the account row and an
/// empty job-search profile, so no separate "register" request exists. The writes are idempotent
/// (INSERT ... ON CONFLICT), so two tabs signing in at once create one account.
/// </summary>
public interface ICurrentAccountService
{
    /// <summary>Signs the caller in: creates the account on first use and returns its plan, limits and role.</summary>
    Task<SignInResult> SignInAsync(SignInCaller caller, CancellationToken ct);
}

/// <inheritdoc cref="ICurrentAccountService"/>
public sealed class CurrentAccountService(IAccountRepository accounts, IPlanPolicyRepository policies,
    IScrapeQuotaRepository quotas, IIdentityDirectory directory) : ICurrentAccountService
{
    public const string AdminRole = "Admin";
    public const string UserRole = "User";

    /// <summary>Longest email address accepted from the identity provider (RFC 5321).</summary>
    private const int MaxEmailLength = 320;
    private const string LimitPeriod = "day";

    public async Task<SignInResult> SignInAsync(SignInCaller caller, CancellationToken ct)
    {
        var sub = caller.Sub;
        var now = DateTime.UtcNow;
        var user = await accounts.FindBySubAsync(sub, ct);
        if (user?.Status == AppUserStatus.Suspended) return new SignInResult(SignInOutcome.AccountInactive);

        if (user?.Email is null)
        {
            string? email;
            if (user is null && caller.FirstGoogleSignIn)
            {
                // AUTH-03: a Google sign-in whose email already belongs to a verified password account must be
                // linked to that account, not become a second one.
                if (await directory.CheckGoogleSignInAsync(sub, ct) is not { } google)
                    return new SignInResult(SignInOutcome.AccountCheckUnavailable);
                if (google.HasPasswordAccount) return new SignInResult(SignInOutcome.GoogleLinkRequired);
                email = google.Email;
            }
            else
            {
                email = caller.StandIn is { } standIn ? standIn.Email : await ReadEmailAsync(sub, ct);
            }

            if (user is null || email is not null)
            {
                // Creates the account, or fills in an email that was still missing. Never overwrites an email.
                await accounts.CreateOrCompleteAsync(sub, email, now, ct);
                user = await accounts.FindBySubAsync(sub, ct)
                    ?? throw new InvalidOperationException("The account was saved but could not be read back.");
            }
        }
        if (user.Status != AppUserStatus.Active) return new SignInResult(SignInOutcome.AccountInactive);

        // Record the login timestamp on every call; this is what the frontend calls right after sign-in.
        user.LastLoginAt = now;
        var userId = user.Id;
        await accounts.RecordSignInAsync(userId, now, ct);

        // Fill in name/avatar once from the identity provider; never overwrite a value the account already has.
        if (string.IsNullOrEmpty(user.DisplayName) || user.AvatarUrl is null)
        {
            var profile = caller.StandIn is null ? await directory.ReadProfileAsync(sub, ct) : null;
            if (profile is { } p && (!string.IsNullOrWhiteSpace(p.DisplayName) || !string.IsNullOrWhiteSpace(p.AvatarUrl)))
            {
                var displayName = p.DisplayName;
                var avatarUrl = p.AvatarUrl;
                await accounts.FillNameAndAvatarAsync(userId, displayName, avatarUrl, ct);
                user.DisplayName = string.IsNullOrEmpty(user.DisplayName) ? p.DisplayName ?? user.DisplayName : user.DisplayName;
                user.AvatarUrl ??= p.AvatarUrl;
            }
        }

        // PROFILE-03: every account has a job-search profile row, empty until the user fills it in.
        var example = caller.StandIn?.Profile;
        if (!await accounts.HasProfileAsync(user.Id, ct))
        {
            await accounts.EnsureProfileAsync(user.Id, example, now, ct);
        }

        var subscription = await accounts.FindSubscriptionAsync(user.Id, ct);
        // An expired Pro subscription is a Free plan again; nothing has to rewrite the row when it expires.
        var plan = ProAccess.Active(subscription, now) ? PlanCodes.Pro : PlanCodes.Free;
        var policy = await policies.GetAsync(plan, ct);
        var day = ProAccess.DayOf(now);
        var groupsUsed = await quotas.GroupsUsedAsync(user.Id, user.CognitoSub, day, ct);
        var facebookJobsUsed = await quotas.RequestedJobsAsync(user.CognitoSub, Platforms.Facebook, day, ct);
        var vieclam24hJobsUsed = await quotas.RequestedJobsAsync(user.CognitoSub, Platforms.Vieclam24h, day, ct);
        return new SignInResult(SignInOutcome.SignedIn, new CurrentAccount(
            plan,
            subscription?.ExpiresAt,
            new AccountLimits(policy.FacebookGroupLimit, policy.PostsPerRun, groupsUsed, ProAccess.ResetAt(now),
                VietnamTime.TimeZoneId, LimitPeriod, policy.FacebookJobsPerDay, facebookJobsUsed,
                policy.Vieclam24hJobsPerDay, vieclam24hJobsUsed),
            caller.IsAdmin || (plan == PlanCodes.Pro && policy.ScrapingEnabled),
            user.Id, user.Email, user.DisplayName, user.AvatarUrl,
            user.Status.ToString(),
            caller.IsAdmin ? AdminRole : UserRole,
            user.CreatedAt, user.UpdatedAt, user.LastLoginAt));
    }

    /// <summary>The caller's email from the identity provider, for display only.</summary>
    private async Task<string?> ReadEmailAsync(string sub, CancellationToken ct)
    {
        // A linked sign-in has already been resolved to the subject of its primary account.
        var email = (await directory.ReadEmailAsync(sub, ct))?.Trim();
        return email is { Length: > 0 and <= MaxEmailLength } ? email : null;
    }
}
