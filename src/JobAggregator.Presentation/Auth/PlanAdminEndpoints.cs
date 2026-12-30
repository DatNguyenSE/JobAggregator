using JobAggregator.Application.Admin;
using JobAggregator.Domain.Entities;
using JobAggregator.Presentation.Http;
using JobAggregator.Presentation.Swagger;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// Administration of accounts and plans: the user list, suspending and reactivating an account, granting Pro
/// and changing the Pro limits. The rules are in <see cref="AdminUserService"/> and
/// <see cref="PlanPolicyService"/>; this class turns their outcomes into responses.
/// </summary>
public static class PlanAdminEndpoints
{
    public record SubscriptionUpdate(string Plan, DateTime? ExpiresAt, int Version, string Reason);
    /// <param name="ScrapingEnabled">Whether Pro accounts may start new runs. Left out, the stored switch is kept.</param>
    /// <param name="FacebookJobsPerDay">Jobs a day over all Facebook runs of one account. Left out, the stored limit is kept.</param>
    /// <param name="Vieclam24hJobsPerDay">The same for Vieclam24h runs.</param>
    public record PolicyUpdate(int FacebookGroupLimit, int PostsPerRun, int Version, string Reason, bool? ScrapingEnabled = null,
        int? FacebookJobsPerDay = null, int? Vieclam24hJobsPerDay = null);
    public record StatusUpdate(string Status, string Reason);

    // The status contract (docs/architecture/admin-account-status-api.md) reserves these fields for optimistic
    // versioning and replay of repeated commands. This implementation has neither: a status has one version and
    // no command is ever a replay.
    private const int StatusVersion = 1;
    private const bool Replayed = false;

    public static void MapPlanAdmin(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin")
            .RequireAuthorization(CognitoAuthentication.AdminPolicy)
            .WithTags(ApiTags.Admin);

        admin.MapGet("/overview", async (int? days, IAdminOverviewService overview, CancellationToken ct) =>
                Results.Ok(await overview.GetAsync(days ?? AdminOverviewService.DefaultDays, ct)))
            .WithSummary("Số liệu tổng quan toàn hệ thống")
            .WithDescription("Số tài khoản, số gói Pro còn hạn, số tài khoản bị khóa, kết quả các lượt cào và số tin mới mỗi ngày theo nguồn trong N ngày gần nhất (giờ Việt Nam, 1 đến 90, mặc định 7).");

        admin.MapGet("/users", ListUsersAsync)
            .WithSummary("Danh sách người dùng hệ thống")
            .WithDescription("Lấy danh sách người dùng phân trang kèm thông tin gói cước và trạng thái tài khoản.");

        admin.MapPut("/users/{id:guid}/status", ChangeStatusAsync)
            .WithSummary("Khóa hoặc mở khóa tài khoản người dùng")
            .WithDescription("Cập nhật trạng thái người dùng (Active / Suspended) và đồng bộ trực tiếp sang AWS Cognito.");

        admin.MapPost("/users/{id:guid}/status/retry-sync", RetryStatusSyncAsync)
            .WithSummary("Thử đồng bộ lại trạng thái khóa/mở với Cognito")
            .WithDescription("Gọi lại Cognito chỉ cho các danh tính (email hoặc Google đã liên kết) chưa đồng bộ được; không đổi trạng thái DB.");

        admin.MapPut("/users/{id:guid}/subscription", ChangeSubscriptionAsync)
            .WithSummary("Cập nhật gói cước cho người dùng")
            .WithDescription("Nâng cấp hoặc chuyển đổi gói cước (Free / Pro) và thời hạn sử dụng cho người dùng.");

        admin.MapGet("/policies", async (IPlanPolicyService policies, CancellationToken ct) =>
                Results.Ok(await policies.ListAsync(ct)))
            .WithSummary("Xem danh sách chính sách các gói cước")
            .WithDescription("Lấy cấu hình hạn mức quét việc làm của gói Free và gói Pro.");

        admin.MapPut("/policies/pro", ChangeProPolicyAsync)
            .WithSummary("Cập nhật thông số chính sách gói Pro")
            .WithDescription("Điều chỉnh giới hạn số group Facebook, số bài viết tối đa mỗi lần quét và bật/tắt việc cào (scrapingEnabled) cho gói Pro.");
    }

    private static async Task<IResult> ListUsersAsync(int? page, IAdminUserService users, CancellationToken ct)
    {
        var result = await users.ListAsync(page ?? 1, ct);
        return Results.Ok(new
        {
            users = result.Users.Select(u => new
            {
                id = u.Id, displayName = u.DisplayName, cognitoSub = u.CognitoSub, status = u.Status.ToString(),
                subscription = u.Subscription,
                email = u.Email,
                statusVersion = StatusVersion,
                statusSync = u.StatusSync,
                statusActions = StatusActions(u)
            }),
            page = result.Page,
            hasMore = result.HasMore
        });
    }

    private static async Task<IResult> ChangeStatusAsync(Guid id, StatusUpdate input, HttpContext context, IAdminUserService users)
    {
        var result = await users.ChangeStatusAsync(id, context.User.Sub(), input.Status, input.Reason, context.RequestAborted);
        return result.Outcome switch
        {
            StatusChange.Changed when result.User is { } user => Results.Ok(new
            {
                operationId = Guid.NewGuid().ToString(),
                replayed = Replayed,
                user = new
                {
                    id = user.Id, displayName = user.DisplayName, cognitoSub = user.CognitoSub,
                    status = user.Status.ToString(), subscription = user.Subscription,
                    statusVersion = StatusVersion,
                    statusSync = user.StatusSync,
                    statusActions = StatusActions(user)
                }
            }),
            StatusChange.Invalid => ApiErrors.Invalid("Trạng thái hoặc lý do không hợp lệ."),
            StatusChange.OwnAccount => ApiErrors.Problem(StatusCodes.Status403Forbidden, "self_account", "Không được khóa chính mình."),
            StatusChange.ProtectedAdmin => ApiErrors.Problem(StatusCodes.Status403Forbidden, "protected_admin", "Không được khóa Admin."),
            StatusChange.ProtectionCheckUnavailable => ApiErrors.Problem(StatusCodes.Status503ServiceUnavailable,
                "protection_check_unavailable", "Không thể kiểm tra quyền bảo vệ tài khoản."),
            _ => Results.NotFound()
        };
    }

    private static async Task<IResult> RetryStatusSyncAsync(Guid id, HttpContext context, IAdminUserService users) =>
        await users.RetryStatusSyncAsync(id, context.RequestAborted) is { } statusSync
            ? Results.Ok(statusSync)
            : Results.NotFound();

    private static async Task<IResult> ChangeSubscriptionAsync(Guid id, SubscriptionUpdate input, HttpContext context,
        IAdminUserService users)
    {
        var result = await users.ChangeSubscriptionAsync(id, context.User.Sub(), input.Plan, input.ExpiresAt, input.Version,
            input.Reason, context.RequestAborted);
        return result.Outcome switch
        {
            SubscriptionChange.Changed => Results.Ok(result.Subscription),
            SubscriptionChange.Invalid => ApiErrors.Invalid("Gói, phiên bản hoặc lý do không hợp lệ."),
            SubscriptionChange.InvalidExpiry => ApiErrors.Invalid("Ngày hết hạn Pro phải là thời điểm UTC trong tương lai."),
            SubscriptionChange.LinkedAccount => ApiErrors.Problem(StatusCodes.Status409Conflict, "linked_account",
                "Tài khoản đã được liên kết. Hãy cập nhật gói của tài khoản chính."),
            SubscriptionChange.Stale => ApiErrors.Stale("Dữ liệu đã thay đổi. Hãy tải lại."),
            _ => Results.NotFound()
        };
    }

    private static async Task<IResult> ChangeProPolicyAsync(PolicyUpdate input, HttpContext context, IPlanPolicyService policies)
    {
        var result = await policies.ChangeProAsync(context.User.Sub(), input.FacebookGroupLimit, input.PostsPerRun,
            input.ScrapingEnabled, input.Version, input.Reason, context.RequestAborted, input.FacebookJobsPerDay,
            input.Vieclam24hJobsPerDay);
        return result.Outcome switch
        {
            PolicyChange.Changed => Results.Ok(result.Policy),
            PolicyChange.Invalid => ApiErrors.Invalid("Hạn mức hoặc lý do không hợp lệ."),
            _ => ApiErrors.Stale("Chính sách đã thay đổi. Hãy tải lại.")
        };
    }

    /// <summary>What the administrator can do with the account next.</summary>
    private static object StatusActions(AdminUser user) => new
    {
        canSuspend = user.Status == AppUserStatus.Active,
        canActivate = user.Status == AppUserStatus.Suspended,
        canRetrySync = user.StatusSync.HasFailed(),
        blockedReason = (string?)null
    };
}
