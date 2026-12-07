using Amazon.Runtime;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation.Auth;

public static class CurrentUserEndpoints
{
    public static void MapCurrentUser(this WebApplication app)
    {
        app.MapGet("/api/me", async (HttpContext context, AppDbContext db, IWebHostEnvironment environment,
            IConfiguration configuration, ILogger<AppDbContext> logger) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var sub = context.User.FindFirst("sub")!.Value;
            var now = DateTime.UtcNow;
            var account = db.AppUsers.AsNoTracking().Where(u => u.CognitoSub == sub);
            var user = await account.SingleOrDefaultAsync(context.RequestAborted);
            if (user?.Status == AppUserStatus.Suspended) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (user?.Email is null)
            {
                string? email;
                if (user is null && context.User.FindFirst("identity_sub") is null &&
                    context.User.FindFirst("username")?.Value.StartsWith("Google_", StringComparison.OrdinalIgnoreCase) == true)
                {
                    var collision = await CheckGoogleAsync(sub, configuration, context.RequestAborted, logger);
                    if (collision is null)
                        return Results.Json(new { message = "Chưa thể kiểm tra tài khoản Google. Vui lòng thử lại." }, statusCode: 503);
                    if (collision.Value.HasPasswordAccount)
                        return Results.Conflict(new
                        {
                            code = "google_link_required",
                            message = "Email này đã có tài khoản JobAggregator. Hãy đổi tài khoản, đăng nhập bằng email và mật khẩu, rồi vào Tài khoản & bảo mật → Liên kết Google."
                        });
                    email = collision.Value.Email;
                }
                else
                {
                    email = await ResolveEmailAsync(context, sub, environment, configuration, logger);
                }
                if (user is null || email is not null)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO "AppUsers" ("Id", "CognitoSub", "Email", "Status", "CreatedAt", "UpdatedAt")
                        VALUES ({Guid.NewGuid()}, {sub}, {email}, 'Active', {now}, {now})
                        ON CONFLICT ("CognitoSub") DO UPDATE
                        SET "Email" = EXCLUDED."Email", "UpdatedAt" = EXCLUDED."UpdatedAt"
                        WHERE "AppUsers"."Email" IS NULL AND EXCLUDED."Email" IS NOT NULL
                            AND "AppUsers"."Status" = 'Active'
                        """, context.RequestAborted);
                    user = await account.SingleAsync(context.RequestAborted);
                }
            }
            if (user.Status != AppUserStatus.Active) return Results.StatusCode(StatusCodes.Status403Forbidden);
            // Record the login timestamp on every call; this endpoint is what the frontend hits right after sign-in.
            user.LastLoginAt = now;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "AppUsers" SET "LastLoginAt" = {now} WHERE "Id" = {user.Id}
                """, context.RequestAborted);
            // Fill in name/avatar once from Cognito/Google; never overwrite a value the account already has.
            if (string.IsNullOrEmpty(user.DisplayName) || user.AvatarUrl is null)
            {
                var profile = environment.IsDevelopment() && context.User.Identity?.AuthenticationType == "DevMockAuth"
                    ? null
                    : await AdminUserEmails.ReadProfileAsync(sub, configuration, context.RequestAborted, logger);
                if (profile is { } p && (!string.IsNullOrWhiteSpace(p.DisplayName) || !string.IsNullOrWhiteSpace(p.AvatarUrl)))
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE "AppUsers" SET
                            "DisplayName" = COALESCE(NULLIF("DisplayName", ''), {p.DisplayName}),
                            "AvatarUrl" = COALESCE("AvatarUrl", {p.AvatarUrl})
                        WHERE "Id" = {user.Id}
                        """, context.RequestAborted);
                    user.DisplayName = string.IsNullOrEmpty(user.DisplayName) ? p.DisplayName ?? user.DisplayName : user.DisplayName;
                    user.AvatarUrl ??= p.AvatarUrl;
                }
            }
            var example = environment.IsDevelopment() && context.User.Identity?.AuthenticationType == "DevMockAuth"
                ? LocalProfileExample.For(sub)
                : null;
            if (!await db.UserProfiles.AnyAsync(row => row.AppUserId == user.Id, context.RequestAborted))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "UserProfiles"
                        ("AppUserId", "DesiredJobTitle", "Skills", "ExperienceMonths", "Province",
                         "PreferredShifts", "CreatedAt", "UpdatedAt")
                    VALUES ({user.Id}, {example?.Title ?? ""}, {example?.Skills}, {example?.Months},
                        {example?.Province}, {example?.Shifts}, {now}, {now})
                    ON CONFLICT ("AppUserId") DO NOTHING
                    """, context.RequestAborted);
            }
            var subscription = await db.UserSubscriptions.AsNoTracking().SingleOrDefaultAsync(s => s.AppUserId == user.Id,context.RequestAborted);
            var plan = subscription?.PlanCode == "Pro" && subscription.ExpiresAt > now ? "Pro" : "Free";
            var policy = await db.PlanPolicies.AsNoTracking().SingleAsync(p => p.Code == plan,context.RequestAborted);
            var day=ProAccess.Day(now);
            var groupsUsed=await db.FacebookGroupDailyUsages.CountAsync(x=>x.AppUserId==user.Id && x.UsageDay==day,context.RequestAborted);
            return Results.Ok(new
            {
                plan, proExpiresAt = subscription?.ExpiresAt,
                limits = new { policy.FacebookGroupLimit, policy.PostsPerRun, groupsUsed, resetsAt=ProAccess.ResetAt(now), resetTimeZone="Asia/Ho_Chi_Minh", period="day" },
                canScrape = context.User.IsInRole("Admin") || (plan == "Pro" && policy.ScrapingEnabled),
                user.Id, user.Email, user.DisplayName, user.AvatarUrl, status = user.Status.ToString(),
                role = context.User.IsInRole("Admin") ? "Admin" : "User",
                user.CreatedAt, user.UpdatedAt, user.LastLoginAt
            });
        })
        .RequireAuthorization()
        .WithTags("User Profile")
        .WithSummary("Thông tin người dùng hiện tại và hạn mức")
        .WithDescription("Trả về thông tin chi tiết người dùng đang đăng nhập, trạng thái gói dịch vụ (Free/Pro) và hạn mức quét tin còn lại trong ngày.");
    }

    private static async Task<(string Email, bool HasPasswordAccount)?> CheckGoogleAsync(string sub,
        IConfiguration configuration, CancellationToken ct, ILogger logger)
    {
        try
        {
            return await GoogleAccountCollision.CheckAsync(sub, configuration, ct, logger);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is AmazonServiceException or AmazonClientException or OperationCanceledException or HttpRequestException)
        {
            logger.LogWarning("Could not check the Cognito account before provisioning ({ErrorType}).", ex.GetType().Name);
            return null;
        }
    }

    private static async Task<string?> ResolveEmailAsync(HttpContext context, string sub,
        IWebHostEnvironment environment, IConfiguration configuration, ILogger logger)
    {
        if (environment.IsDevelopment() && context.User.Identity?.AuthenticationType == "DevMockAuth")
            return context.User.FindFirst("email")?.Value;

        try
        {
            // The middleware has already resolved linked sign-ins to the primary account's sub.
            var emails = await AdminUserEmails.ReadAsync([sub], configuration, context.RequestAborted, logger);
            var email = emails.GetValueOrDefault(sub)?.Trim();
            return email is { Length: > 0 and <= 320 } ? email : null;
        }
        catch (AmazonClientException ex)
        {
            logger.LogWarning("Could not look up the Cognito email ({ErrorType}).", ex.GetType().Name);
            return null;
        }
    }

    private sealed record LocalProfileExample(string Title, string Skills, int Months, string Province, string Shifts)
    {
        public static LocalProfileExample? For(string sub) => sub switch
        {
            "00000000-0000-0000-0000-000000000001" =>
                new("Lập trình viên .NET", "C#, ASP.NET Core, PostgreSQL", 24, "TP. Hồ Chí Minh", "Giờ hành chính"),
            "00000000-0000-0000-0000-000000000002" =>
                new("Nhân viên văn phòng", "Excel, soạn thảo văn bản", 12, "TP. Hồ Chí Minh", "Giờ hành chính"),
            "00000000-0000-0000-0000-000000000004" =>
                new("Nhân viên pha chế", "Pha chế cà phê, phục vụ khách", 6, "TP. Hồ Chí Minh", "Ca sáng"),
            _ => null,
        };
    }
}
