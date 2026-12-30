using JobAggregator.Application.Accounts;
using JobAggregator.Presentation.Http;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// A suspended account is refused on every request, even while its token is still valid: the token only proves
/// who the caller is, the database says whether the account may still be used.
/// </summary>
internal static class AccountStatusMiddleware
{
    private const string SuspendedMessage = "Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.";

    public static void UseAccountStatus(this WebApplication app) => app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            // The local stand-in administrator is created on first use instead of being checked (DevelopmentAuth).
            if (!await DevelopmentAuth.EnsureSeededAsync(context))
            {
                var access = context.RequestServices.GetRequiredService<IAccountAccessService>();
                if (await access.IsSuspendedAsync(context.User.Sub(), context.RequestAborted))
                {
                    await WriteSuspendedAsync(context);
                    return;
                }
            }
        }
        await next(context);
    });

    /// <summary>
    /// 403 <c>account_suspended</c>. The CORS middleware earlier in the pipeline adds the headers the browser
    /// needs to read this answer, and only for the configured origin.
    /// </summary>
    public static Task WriteSuspendedAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(new ApiError(ApiErrors.AccountSuspended, SuspendedMessage), context.RequestAborted);
    }
}
