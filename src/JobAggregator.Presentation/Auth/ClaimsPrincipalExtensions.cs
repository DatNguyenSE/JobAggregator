using System.Security.Claims;

namespace JobAggregator.Presentation.Auth;

/// <summary>What the endpoints read from the signed-in caller.</summary>
internal static class ClaimsPrincipalExtensions
{
    public const string SubjectClaim = "sub";

    /// <summary>
    /// The Cognito subject that owns the caller's data. For a linked Google sign-in this is already the subject of
    /// the primary account (<see cref="AccountIdentityMiddleware"/>). Token validation guarantees it is present.
    /// </summary>
    public static string Sub(this ClaimsPrincipal user) =>
        user.FindFirst(SubjectClaim)?.Value
        ?? throw new InvalidOperationException("The authenticated caller has no subject claim.");

    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole(CognitoAuthentication.AdminRole);
}
