using JobAggregator.Application.Accounts;
using JobAggregator.Presentation.Http;
using JobAggregator.Presentation.Swagger;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// Linking a Google sign-in to an email account (AUTH-04, AUTH-05). The email account starts the link and gets a
/// single-use ticket, then the Google session completes it with that ticket. The rules are in
/// <see cref="AccountLinkService"/>; this class turns its outcomes into responses.
/// </summary>
public static class AccountSecurityEndpoints
{
    public record StartLink(string IdToken);
    public record CompleteLink(string Ticket, string IdToken);

    public static void MapAccountSecurity(this WebApplication app)
    {
        var routes = app.MapGroup("/api/account")
            .RequireAuthorization()
            .WithTags(ApiTags.AccountSecurity);

        routes.MapGet("/security", async (HttpContext context, IAccountAccessService access, CancellationToken ct) =>
                Results.Ok(new
                {
                    googleLinked = await access.HasGoogleLinkAsync(context.User.Sub(), ct),
                    linkedLogin = context.User.HasClaim(x => x.Type == AccountIdentityMiddleware.IdentitySubjectClaim)
                }))
            .WithSummary("Kiểm tra trạng thái liên kết tài khoản")
            .WithDescription("Kiểm tra xem tài khoản hiện tại đã liên kết với Google hay chưa và thông tin đăng nhập liên kết.");

        routes.MapPost("/link/start", StartLinkAsync)
            .WithSummary("Bắt đầu quá trình liên kết Google")
            .WithDescription("Xác thực IdToken email hiện tại và tạo ticket liên kết có hiệu lực trong 5 phút.");

        routes.MapPost("/link/complete", CompleteLinkAsync)
            .WithSummary("Hoàn tất liên kết với tài khoản Google")
            .WithDescription("Xác thực IdToken Google và ticket để hợp nhất định danh người dùng.");
    }

    private static async Task<IResult> StartLinkAsync(StartLink input, HttpContext context, IAccountLinkService links,
        CancellationToken ct)
    {
        var result = await links.StartAsync(OriginalSub(context), input.IdToken, ct);
        switch (result.Status)
        {
            case LinkStart.Started:
                context.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new { ticket = result.Ticket, expiresAt = result.ExpiresAt });
            case LinkStart.LoginTooOld:
                return Conflict("Hãy đăng xuất, đăng nhập lại bằng email và mật khẩu rồi liên kết trong vòng 5 phút.");
            case LinkStart.AlreadyLinked:
                return Conflict("Tài khoản này đã có liên kết Google.");
            default:
                return Results.Forbid();
        }
    }

    private static async Task<IResult> CompleteLinkAsync(CompleteLink input, HttpContext context, IAccountLinkService links,
        CancellationToken ct)
    {
        var result = await links.CompleteAsync(OriginalSub(context), context.User.IsAdmin(), input.Ticket, input.IdToken, ct);
        return result switch
        {
            LinkComplete.Linked => Results.Ok(new { linked = true }),
            LinkComplete.InvalidTicket => ApiErrors.Invalid("Yêu cầu liên kết không hợp lệ."),
            LinkComplete.TicketExpired => Conflict("Yêu cầu liên kết đã hết hạn. Hãy bắt đầu lại từ tài khoản email."),
            LinkComplete.GoogleAccountInUse => Conflict(
                "Tài khoản Google này đã có gói Pro hoặc dữ liệu riêng. Không thể gộp chung; dữ liệu hai bên được giữ nguyên."),
            LinkComplete.AlreadyLinked => Conflict("Một trong hai tài khoản đã được liên kết từ trước. Hãy tải lại trang tài khoản."),
            LinkComplete.LoginTooOld => Conflict("Cần đăng nhập Google mới để xác nhận liên kết. Hãy bắt đầu lại."),
            _ => Results.Forbid()
        };
    }

    /// <summary>The subject the caller really signed in with, before a linked sign-in was mapped to its primary account.</summary>
    private static string OriginalSub(HttpContext context) =>
        context.User.FindFirst(AccountIdentityMiddleware.IdentitySubjectClaim)?.Value ?? context.User.Sub();

    private static IResult Conflict(string message) =>
        ApiErrors.Problem(StatusCodes.Status409Conflict, "account_link_conflict", message);
}
