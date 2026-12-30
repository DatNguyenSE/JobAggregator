using System.Security.Claims;
using JobAggregator.Application.Accounts;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// A Google sign-in that was linked to an account acts as that account: the caller's subject is replaced by the
/// primary account's subject, so plan, profile and history are shared. The original subject is kept in the
/// <see cref="IdentitySubjectClaim"/> claim for the link endpoints.
/// </summary>
public static class AccountIdentityMiddleware
{
    /// <summary>Present only on a linked sign-in: the Cognito subject the caller really signed in with.</summary>
    public const string IdentitySubjectClaim = "identity_sub";

    public static void UseAccountIdentity(this WebApplication app) => app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/api/account")) context.Response.Headers.CacheControl = "no-store";
        if (context.User.Identity is ClaimsIdentity { IsAuthenticated: true } identity)
        {
            var original = context.User.Sub();
            var access = context.RequestServices.GetRequiredService<IAccountAccessService>();
            if (await access.FindLinkAsync(original, context.RequestAborted) is { } link)
            {
                if (link.Suspended)
                {
                    await AccountStatusMiddleware.WriteSuspendedAsync(context);
                    return;
                }
                identity.AddClaim(new Claim(IdentitySubjectClaim, original));
                identity.RemoveClaim(identity.FindFirst(ClaimsPrincipalExtensions.SubjectClaim)!);
                identity.AddClaim(new Claim(ClaimsPrincipalExtensions.SubjectClaim, link.PrimarySub));
                // A linked social login never inherits or carries administrative privileges.
                foreach (var role in identity.FindAll(identity.RoleClaimType).ToList()) identity.RemoveClaim(role);
            }
        }
        await next(context);
    });
}
