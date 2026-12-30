namespace JobAggregator.Application.Accounts;

/// <summary>Name and avatar the identity provider holds for one sign-in.</summary>
public readonly record struct IdentityProfile(string? DisplayName, string? AvatarUrl);

/// <summary>A Google sign-in: its email, and whether a verified password account already uses that email.</summary>
public readonly record struct GoogleSignIn(string Email, bool HasPasswordAccount);

/// <summary>Why the identity provider did not take a change. <paramref name="Code"/> is the provider's error code.</summary>
public sealed record IdentityError(string Code, string Message);

/// <summary>
/// The user directory behind sign-in (Amazon Cognito). The account services only know this interface; the API
/// project implements it (CognitoIdentityDirectory), so nothing in this project depends on the Cognito SDK.
/// A sign-in is identified by its subject ("sub").
/// </summary>
public interface IIdentityDirectory
{
    /// <summary>The email of one sign-in, for display only. Null when it has none or the directory cannot be reached.</summary>
    Task<string?> ReadEmailAsync(string sub, CancellationToken ct);

    /// <summary>
    /// Emails by subject, for display only: an email is never used to merge accounts or grant access. A subject
    /// whose email could not be read is left out.
    /// </summary>
    Task<Dictionary<string, string?>> ReadEmailsAsync(IEnumerable<string> subjects, CancellationToken ct);

    /// <summary>The name and avatar the directory holds for a sign-in, or null when it holds none.</summary>
    Task<IdentityProfile?> ReadProfileAsync(string sub, CancellationToken ct);

    /// <summary>
    /// For a Google sign-in: its email and whether a verified password account already has that email.
    /// Null when this could not be checked, so the caller must not create an account yet.
    /// </summary>
    Task<GoogleSignIn?> CheckGoogleSignInAsync(string sub, CancellationToken ct);

    /// <summary>Throws when no user directory is configured, before anything is changed on its behalf.</summary>
    void EnsureConfigured();

    /// <summary>Whether a sign-in belongs to the administrators group. Throws when the directory cannot answer.</summary>
    Task<bool> IsAdministratorAsync(string sub, CancellationToken ct);

    /// <summary>
    /// Allows or blocks one sign-in at the directory. Returns null when it was done, or the provider's error;
    /// a provider error is never thrown.
    /// </summary>
    Task<IdentityError?> SetEnabledAsync(string sub, bool enabled, CancellationToken ct);
}

/// <summary>
/// Proof of a recent login: an ID token of the identity provider, validated separately from the access token that
/// authorizes the request. The API project implements it (IdentityProofValidator).
/// </summary>
public interface ILoginProofValidator
{
    /// <summary>
    /// True when <paramref name="idToken"/> is a valid ID token of <paramref name="subject"/>, issued by a login
    /// at or after <paramref name="since"/>, through Google (<paramref name="google"/>) or with a password.
    /// </summary>
    Task<bool> IsValidAsync(string idToken, string subject, bool google, DateTime since, CancellationToken ct);
}
