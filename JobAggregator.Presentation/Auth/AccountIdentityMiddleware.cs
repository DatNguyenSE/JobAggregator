using System.Security.Claims;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation.Auth;

public static class AccountIdentityMiddleware
{
    public static void UseAccountIdentity(this WebApplication app) => app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/api/account")) context.Response.Headers.CacheControl = "no-store";
        if (context.User.Identity is ClaimsIdentity { IsAuthenticated: true } identity)
        {
            var original = identity.FindFirst("sub")!.Value;
            var db = context.RequestServices.GetRequiredService<AppDbContext>();
            var link = await db.AccountIdentities.AsNoTracking().SingleOrDefaultAsync(x => x.CognitoSub == original, context.RequestAborted);
            if (link != null)
            {
                var target = await db.AppUsers.AsNoTracking().SingleAsync(x => x.Id == link.AppUserId, context.RequestAborted);
                if (target.Status != AppUserStatus.Active || await db.AppUsers.AnyAsync(x => x.CognitoSub == original && x.Status != AppUserStatus.Active, context.RequestAborted))
                {
                    context.Response.StatusCode = 403;
                    context.Response.ContentType = "application/json";
                    if (context.Request.Headers.TryGetValue("Origin", out var origin))
                    {
                        context.Response.Headers.AccessControlAllowOrigin = origin;
                        context.Response.Headers.AccessControlAllowCredentials = "true";
                    }
                    await context.Response.WriteAsync("{\"code\":\"account_suspended\",\"message\":\"Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.\"}");
                    return;
                }
                identity.AddClaim(new Claim("identity_sub", original));
                identity.RemoveClaim(identity.FindFirst("sub")!);
                identity.AddClaim(new Claim("sub", target.CognitoSub));
                // A linked social login never inherits or carries administrative privileges.
                foreach (var role in identity.FindAll(identity.RoleClaimType).ToList()) identity.RemoveClaim(role);
            }
        }
        await next(context);
    });
}
