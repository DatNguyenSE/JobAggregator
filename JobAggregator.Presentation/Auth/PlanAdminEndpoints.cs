using System.Text.Json;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;

namespace JobAggregator.Presentation.Auth;

public static class PlanAdminEndpoints
{
    public record SubscriptionUpdate(string Plan, DateTime? ExpiresAt, int Version, string Reason);
    public record PolicyUpdate(int FacebookGroupLimit, int PostsPerRun, int Version, string Reason);
    public record StatusUpdate(string Status, string Reason);

    public static void MapPlanAdmin(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin")
            .RequireAuthorization("Admin")
            .WithTags("Admin Management");

        admin.MapGet("/users", async (int? page, AppDbContext db, IConfiguration config, CancellationToken ct) => {
            var number = Math.Clamp(page ?? 1, 1, 10000);
            var users = await db.AppUsers.AsNoTracking().Where(u => !db.AccountIdentities.Any(i => i.CognitoSub == u.CognitoSub)).OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id)
                .Skip((number - 1) * 20).Take(21).Select(u => new {
                    id = u.Id, displayName = u.DisplayName, cognitoSub = u.CognitoSub, status = u.Status.ToString(),
                    subscription = db.UserSubscriptions.Where(s => s.AppUserId == u.Id).Select(s => new {s.PlanCode,s.ExpiresAt,s.Version}).FirstOrDefault(),
                    statusVersion = 1,
                    statusSync = new { state = "Synced", operationId = (string?)null, desiredStatus = (string?)null, updatedAt = (string?)null, errorCode = (string?)null, message = (string?)null },
                    statusActions = new { canSuspend = u.Status == AppUserStatus.Active, canActivate = u.Status == AppUserStatus.Suspended, canRetrySync = false, blockedReason = (string?)null }
                }).ToListAsync(ct);
            var emails = await AdminUserEmails.ReadAsync(users.Take(20).Select(u => u.cognitoSub), config, ct);
            return Results.Ok(new { users = users.Take(20).Select(u => new {
                u.id, u.displayName, u.cognitoSub, u.status, u.subscription,
                email = emails.GetValueOrDefault(u.cognitoSub),
                u.statusVersion, u.statusSync, u.statusActions
            }), page = number, hasMore = users.Count > 20 });
        })
        .WithSummary("Danh sách người dùng hệ thống")
        .WithDescription("Lấy danh sách người dùng phân trang kèm thông tin gói cước và trạng thái tài khoản.");
        
        admin.MapPut("/users/{id:guid}/status", async (Guid id, StatusUpdate input, HttpContext context, AppDbContext db, IConfiguration config) => {
            if (input.Status is not ("Active" or "Suspended") || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 500)
                return Results.BadRequest(new {message="Trạng thái hoặc lý do không hợp lệ."});

            var sub = context.User.FindFirst("sub")!.Value;
            await using var tx = await db.Database.BeginTransactionAsync(context.RequestAborted);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 0))",context.RequestAborted);
            
            var targetUser = await db.AppUsers.SingleOrDefaultAsync(u => u.Id == id, context.RequestAborted);
            if (targetUser == null) return Results.NotFound();
            
            if (targetUser.CognitoSub == sub)
                return Results.Json(new {code="self_account",message="Không được khóa chính mình."}, statusCode: 403);
                
            var userPoolId = config["Cognito:UserPoolId"];
            if (string.IsNullOrEmpty(userPoolId)) return Results.StatusCode(500);

            using var cognitoClient = new AmazonCognitoIdentityProviderClient();
            var targetIdentities = await db.AccountIdentities.Where(i => i.AppUserId == id).Select(i => i.CognitoSub).ToListAsync(context.RequestAborted);
            targetIdentities.Add(targetUser.CognitoSub);
            
            foreach(var identitySub in targetIdentities) {
                try {
                    var groups = await cognitoClient.AdminListGroupsForUserAsync(new AdminListGroupsForUserRequest {
                        UserPoolId = userPoolId, Username = identitySub
                    }, context.RequestAborted);
                    if (groups.Groups.Any(g => g.GroupName == "Admin"))
                        return Results.Json(new {code="protected_admin",message="Không được khóa Admin."}, statusCode: 403);
                } catch (Exception) {
                    return Results.Json(new {code="protection_check_unavailable",message="Không thể kiểm tra quyền bảo vệ tài khoản."}, statusCode: 503);
                }
            }
            
            var before = JsonSerializer.Serialize(new { status = targetUser.Status.ToString() });
            targetUser.Status = Enum.Parse<AppUserStatus>(input.Status);
            var after = JsonSerializer.Serialize(new { status = targetUser.Status.ToString() });
            targetUser.UpdatedAt = DateTime.UtcNow;

            db.AdminAudits.Add(Audit(context,"account.status.update",id.ToString(),input.Reason,before,after));
            await db.SaveChangesAsync(context.RequestAborted);

            foreach(var identitySub in targetIdentities) {
                try {
                    if (input.Status == "Suspended")
                        await cognitoClient.AdminDisableUserAsync(new AdminDisableUserRequest { UserPoolId = userPoolId, Username = identitySub }, context.RequestAborted);
                    else
                        await cognitoClient.AdminEnableUserAsync(new AdminEnableUserRequest { UserPoolId = userPoolId, Username = identitySub }, context.RequestAborted);
                } catch (Exception ex) {
                    return Results.Json(new {code="cognito_sync_failed",message="Đồng bộ Cognito thất bại: " + ex.Message}, statusCode: 500);
                }
            }
            
            await tx.CommitAsync(context.RequestAborted);
            var subscription = await db.UserSubscriptions.Where(s => s.AppUserId == id).Select(s => new {s.PlanCode,s.ExpiresAt,s.Version}).FirstOrDefaultAsync();
            
            return Results.Ok(new {
                operationId = Guid.NewGuid().ToString(),
                replayed = false,
                user = new {
                    id = targetUser.Id, displayName = targetUser.DisplayName, cognitoSub = targetUser.CognitoSub, status = targetUser.Status.ToString(), subscription,
                    statusVersion = 1,
                    statusSync = new { state = "Synced", operationId = (string?)null, desiredStatus = (string?)null, updatedAt = (string?)null, errorCode = (string?)null, message = (string?)null },
                    statusActions = new { canSuspend = targetUser.Status == AppUserStatus.Active, canActivate = targetUser.Status == AppUserStatus.Suspended, canRetrySync = false, blockedReason = (string?)null }
                }
            });
        })
        .WithSummary("Khóa hoặc mở khóa tài khoản người dùng")
        .WithDescription("Cập nhật trạng thái người dùng (Active / Suspended) và đồng bộ trực tiếp sang AWS Cognito.");

        admin.MapGet("/policies", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.PlanPolicies.AsNoTracking().OrderBy(p => p.Code).ToListAsync(ct)))
        .WithSummary("Xem danh sách chính sách các gói cước")
        .WithDescription("Lấy cấu hình hạn mức quét việc làm của gói Free và gói Pro.");

        admin.MapPut("/users/{id:guid}/subscription", async (Guid id, SubscriptionUpdate input, HttpContext context, AppDbContext db) => {
            if (input.Plan is not ("Free" or "Pro") || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 500 || input.Version < 0)
                return Results.BadRequest(new {message="Gói, phiên bản hoặc lý do không hợp lệ."});
            if(input.Plan == "Pro" && (input.ExpiresAt is null || input.ExpiresAt.Value.Kind != DateTimeKind.Utc || input.ExpiresAt <= DateTime.UtcNow))
                return Results.BadRequest(new {message="Ngày hết hạn Pro phải là thời điểm UTC trong tương lai."});
            await using var tx = await db.Database.BeginTransactionAsync(context.RequestAborted);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 0))",context.RequestAborted);
            if(!await db.AppUsers.AnyAsync(u => u.Id == id,context.RequestAborted)) return Results.NotFound();
            if (await db.AccountIdentities.AnyAsync(i => db.AppUsers.Any(u => u.Id == id && u.CognitoSub == i.CognitoSub), context.RequestAborted))
                return Results.Conflict(new {message="Tài khoản đã được liên kết. Hãy cập nhật gói của tài khoản chính."});
            var row = await db.UserSubscriptions.SingleOrDefaultAsync(s => s.AppUserId == id,context.RequestAborted);
            if((row?.Version ?? 0) != input.Version) return Results.Conflict(new {message="Dữ liệu đã thay đổi. Hãy tải lại."});
            var before=JsonSerializer.Serialize(row);
            if(row == null){row=new UserSubscription {AppUserId=id,Version=0};db.UserSubscriptions.Add(row);}
            row.PlanCode=input.Plan;row.ExpiresAt=input.Plan=="Pro" ? input.ExpiresAt : null;row.Version++;row.UpdatedAt=DateTime.UtcNow;
            db.AdminAudits.Add(Audit(context,"subscription.update",id.ToString(),input.Reason,before,JsonSerializer.Serialize(row)));
            await db.SaveChangesAsync(context.RequestAborted);await tx.CommitAsync(context.RequestAborted);
            return Results.Ok(row);
        })
        .WithSummary("Cập nhật gói cước cho người dùng")
        .WithDescription("Nâng cấp hoặc chuyển đổi gói cước (Free / Pro) và thời hạn sử dụng cho người dùng.");

        admin.MapPut("/policies/pro", async (PolicyUpdate input, HttpContext context, AppDbContext db) => {
            if(input.FacebookGroupLimit is < 1 or > 1000 || input.PostsPerRun is < 1 or > 500 || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length>500)
                return Results.BadRequest(new {message="Hạn mức hoặc lý do không hợp lệ."});
            await using var tx=await db.Database.BeginTransactionAsync(context.RequestAborted);
            var policy=await db.PlanPolicies.SingleAsync(p=>p.Code=="Pro",context.RequestAborted);
            if(policy.Version!=input.Version)return Results.Conflict(new {message="Chính sách đã thay đổi. Hãy tải lại."});
            var before=JsonSerializer.Serialize(policy);
            policy.FacebookGroupLimit=input.FacebookGroupLimit;policy.PostsPerRun=input.PostsPerRun;policy.Version++;
            db.AdminAudits.Add(Audit(context,"policy.update","Pro",input.Reason,before,JsonSerializer.Serialize(policy)));
            try {await db.SaveChangesAsync(context.RequestAborted);await tx.CommitAsync(context.RequestAborted);}
            catch(DbUpdateConcurrencyException){return Results.Conflict(new {message="Chính sách đã thay đổi. Hãy tải lại."});}
            return Results.Ok(policy);
        })
        .WithSummary("Cập nhật thông số chính sách gói Pro")
        .WithDescription("Điều chỉnh giới hạn số group Facebook và số bài viết tối đa mỗi lần quét cho gói Pro.");
    }
    private static AdminAudit Audit(HttpContext context,string action,string target,string reason,string before,string after) => new() {
        ActorSub=context.User.FindFirst("sub")!.Value,Action=action,Target=target,Reason=reason.Trim(),BeforeJson=before,AfterJson=after
    };
}
