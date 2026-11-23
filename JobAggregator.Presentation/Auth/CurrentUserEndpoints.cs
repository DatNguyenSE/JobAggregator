using JobAggregator.BusinessLogic.Services;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation.Auth;

public static class CurrentUserEndpoints
{
    public static void MapCurrentUser(this WebApplication app)
    {
        app.MapGet("/api/me", async (HttpContext context, AppDbContext db) =>
        {
            var sub = context.User.FindFirst("sub")!.Value;
            var id = Guid.NewGuid();
            var now = DateTime.UtcNow;
            // One database operation handles concurrent first requests without duplicate users.
            // Do not infer profile fields from access tokens or treat every API call as a new login.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "AppUsers" ("Id", "CognitoSub", "Status", "CreatedAt", "UpdatedAt")
                VALUES ({id}, {sub}, 'Active', {now}, {now})
                ON CONFLICT ("CognitoSub") DO NOTHING
                """, context.RequestAborted);
            var user = await db.AppUsers.AsNoTracking().SingleAsync(u => u.CognitoSub == sub, context.RequestAborted);
            if (user.Status != AppUserStatus.Active) return Results.StatusCode(StatusCodes.Status403Forbidden);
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
                user.Id, user.DisplayName, user.AvatarUrl, status = user.Status.ToString(),
                role = context.User.IsInRole("Admin") ? "Admin" : "User",
                user.CreatedAt, user.UpdatedAt, user.LastLoginAt
            });
        })
        .RequireAuthorization()
        .WithTags("User Profile")
        .WithSummary("Thông tin người dùng hiện tại và hạn mức")
        .WithDescription("Trả về thông tin chi tiết người dùng đang đăng nhập, trạng thái gói dịch vụ (Free/Pro) và hạn mức quét tin còn lại trong ngày.");
    }
}
