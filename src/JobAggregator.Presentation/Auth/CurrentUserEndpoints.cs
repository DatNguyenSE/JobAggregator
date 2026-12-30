using JobAggregator.Application.Accounts;
using JobAggregator.Presentation.Http;
using JobAggregator.Presentation.Swagger;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// <c>GET /api/me</c>: the Angular app calls it right after sign-in to learn who the caller is (plan, limits,
/// role). The first call also creates the account, so no separate "register" request exists; the rules are in
/// <see cref="CurrentAccountService"/>.
/// </summary>
public static class CurrentUserEndpoints
{
    private const string GoogleUsernamePrefix = "Google_";

    public static void MapCurrentUser(this WebApplication app)
    {
        app.MapGet("/api/me", GetCurrentUserAsync)
            .RequireAuthorization()
            .WithTags(ApiTags.UserProfile)
            .WithSummary("Thông tin người dùng hiện tại và hạn mức")
            .WithDescription("Trả về thông tin chi tiết người dùng đang đăng nhập, trạng thái gói dịch vụ (Free/Pro) và hạn mức quét tin còn lại trong ngày.");
    }

    private static async Task<IResult> GetCurrentUserAsync(HttpContext context, ICurrentAccountService accounts)
    {
        context.Response.Headers.CacheControl = "no-store";
        var caller = new SignInCaller(context.User.Sub(), context.User.IsAdmin(), IsFirstGoogleSignIn(context),
            DevelopmentAuth.StandInFor(context.User));
        var result = await accounts.SignInAsync(caller, context.RequestAborted);
        return result.Outcome switch
        {
            SignInOutcome.SignedIn => Results.Ok(result.Account),
            SignInOutcome.AccountCheckUnavailable => ApiErrors.Problem(StatusCodes.Status503ServiceUnavailable,
                "account_check_unavailable", "Chưa thể kiểm tra tài khoản Google. Vui lòng thử lại."),
            SignInOutcome.GoogleLinkRequired => ApiErrors.Problem(StatusCodes.Status409Conflict, "google_link_required",
                "Email này đã có tài khoản JobAggregator. Hãy đổi tài khoản, đăng nhập bằng email và mật khẩu, rồi vào Tài khoản & bảo mật → Liên kết Google."),
            _ => Results.StatusCode(StatusCodes.Status403Forbidden)
        };
    }

    /// <summary>True for a Google sign-in that is not linked to an account yet (a linked one carries the identity claim).</summary>
    private static bool IsFirstGoogleSignIn(HttpContext context) =>
        context.User.FindFirst(AccountIdentityMiddleware.IdentitySubjectClaim) is null &&
        context.User.FindFirst("username")?.Value.StartsWith(GoogleUsernamePrefix, StringComparison.OrdinalIgnoreCase) == true;
}
