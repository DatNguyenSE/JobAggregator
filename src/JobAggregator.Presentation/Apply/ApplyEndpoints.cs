using JobAggregator.Application.ApplyByEmail;
using JobAggregator.Application.Catalog;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Swagger;

namespace JobAggregator.Presentation.Apply;

/// <summary>
/// Apply by email: the cover letter template, the CV, the Gmail permission, and preview/send per job. Every route
/// works on the caller's own data only. Only the Gmail callback is anonymous: Google redirects the browser there,
/// and its single-use state identifies the account.
/// </summary>
internal static class ApplyEndpoints
{
    internal sealed record TemplateInput(string? Body);
    internal sealed record CvConfirmInput(string? Key, string? FileName);
    internal sealed record SendInput(string? To, string? Subject, string? Body);

    public static void MapApplyByEmail(this WebApplication app)
    {
        var account = app.MapGroup("/api/account").RequireAuthorization().WithTags(ApiTags.ApplyByEmail);

        account.MapGet("/apply-template", async (HttpContext context, IJobUserStatusService users, IApplyTemplateService templates,
            CancellationToken ct) => await AsAccount(context, users, ct, async id =>
                Results.Ok(new { body = await templates.GetAsync(id, ct), variables = ApplyTemplateRenderer.Variables })))
            .WithSummary("Mẫu thư ứng tuyển của tài khoản");

        account.MapPut("/apply-template", async (TemplateInput input, HttpContext context, IJobUserStatusService users,
            IApplyTemplateService templates, CancellationToken ct) => await AsAccount(context, users, ct, async id =>
                await templates.SaveAsync(id, input.Body, ct)
                    ? Results.Ok(new { body = await templates.GetAsync(id, ct), variables = ApplyTemplateRenderer.Variables })
                    : Results.ValidationProblem(new Dictionary<string, string[]>
                        { ["body"] = [$"Mẫu thư tối đa {ApplyTemplateService.MaxLength} ký tự."] })))
            .WithSummary("Lưu mẫu thư ứng tuyển")
            .WithDescription("Dùng {{ho_ten}}, {{ten_cong_ty}}, {{vi_tri}}. Gửi nội dung rỗng để xóa mẫu.");

        account.MapGet("/cv", async (HttpContext context, IJobUserStatusService users, ICvService cvs, CancellationToken ct) =>
                await AsAccount(context, users, ct, async id =>
                    Results.Ok(new { configured = cvs.IsConfigured, cv = await cvs.GetAsync(id, ct), maxBytes = CvService.MaxBytes })))
            .WithSummary("CV đã lưu của tài khoản");

        account.MapPost("/cv/upload-url", async (HttpContext context, IJobUserStatusService users, ICvService cvs,
            CancellationToken ct) => await AsAccount(context, users, ct, id =>
                Task.FromResult(cvs.CreateUpload(id) is { } upload ? Results.Ok(upload) : NotConfigured("CV"))))
            .WithSummary("URL tải CV lên (PDF, tối đa 5 MB, hiệu lực 10 phút)");

        account.MapPost("/cv", async (CvConfirmInput input, HttpContext context, IJobUserStatusService users, ICvService cvs,
            CancellationToken ct) => await AsAccount(context, users, ct, async id =>
            {
                var (result, cv) = await cvs.ConfirmAsync(id, input.Key, input.FileName, ct);
                return result switch
                {
                    CvConfirm.Saved => Results.Ok(new { cv }),
                    CvConfirm.NotConfigured => NotConfigured("CV"),
                    CvConfirm.InvalidKey or CvConfirm.NotUploaded => Results.ValidationProblem(new Dictionary<string, string[]>
                        { ["key"] = ["Không tìm thấy tệp vừa tải lên. Hãy tải lại."] }),
                    CvConfirm.TooLarge => Results.ValidationProblem(new Dictionary<string, string[]>
                        { ["file"] = ["CV tối đa 5 MB."] }),
                    _ => Results.ValidationProblem(new Dictionary<string, string[]>
                        { ["file"] = ["Chỉ nhận CV dạng PDF."] })
                };
            }))
            .WithSummary("Xác nhận CV vừa tải lên")
            .WithDescription("Kiểm tra kích thước và chữ ký PDF. Tệp không hợp lệ bị xóa. CV mới thay CV cũ.");

        account.MapGet("/gmail", async (HttpContext context, IJobUserStatusService users, IGmailConnectionService gmail,
            CancellationToken ct) => await AsAccount(context, users, ct, async id => Results.Ok(await gmail.StatusAsync(id, ct))))
            .WithSummary("Trạng thái kết nối Gmail");

        account.MapPost("/gmail/connect", async (HttpContext context, IJobUserStatusService users, IGmailConnectionService gmail,
            CancellationToken ct) => await AsAccount(context, users, ct, async id =>
                await gmail.StartAsync(id, ct) is { } url ? Results.Ok(new { authorizeUrl = url }) : NotConfigured("Gmail")))
            .WithSummary("Bắt đầu kết nối Gmail (quyền gmail.send)")
            .WithDescription("Trả URL màn hình cấp quyền của Google. Trình duyệt chuyển tới URL này.");

        account.MapPost("/gmail/disconnect", async (HttpContext context, IJobUserStatusService users, IGmailConnectionService gmail,
            CancellationToken ct) => await AsAccount(context, users, ct, async id =>
            {
                await gmail.DisconnectAsync(id, ct);
                return Results.Ok(await gmail.StatusAsync(id, ct));
            }))
            .WithSummary("Ngắt kết nối Gmail và thu hồi quyền tại Google");

        app.MapGet("/api/account/gmail/callback", async (string? state, string? code, string? error, HttpContext context,
            IGmailConnectionService gmail, IConfiguration configuration, CancellationToken ct) =>
        {
            var result = await gmail.CompleteAsync(state, code, error, ct);
            var outcome = result switch
            {
                GmailConnectResult.Connected => "connected",
                GmailConnectResult.Denied => "denied",
                GmailConnectResult.ScopeMissing => "scope",
                GmailConnectResult.InvalidState => "expired",
                _ => "failed"
            };
            // The redirect target is fixed by configuration, never taken from the request.
            return Results.Redirect($"{BrowserCors.Origin(configuration)}/profile?tab=apply&gmail={outcome}");
        })
            .AllowAnonymous()
            .WithTags(ApiTags.ApplyByEmail)
            .WithSummary("Google chuyển về sau khi cấp quyền Gmail");

        var jobs = app.MapGroup("/api/jobs").RequireAuthorization().WithTags(ApiTags.ApplyByEmail);

        jobs.MapPost("/{id:guid}/apply/preview", async (Guid id, HttpContext context, IApplyEmailService apply,
            CancellationToken ct) => await apply.PreviewAsync(Sub(context), id, ct) is { } preview
                ? Results.Ok(preview) : Results.NotFound())
            .WithSummary("Thư ứng tuyển soạn sẵn cho một tin")
            .WithDescription("Người nhận, tiêu đề theo yêu cầu của bài, nội dung từ mẫu thư, CV đính kèm, và những gì còn thiếu.");

        jobs.MapPost("/{id:guid}/apply", async (Guid id, SendInput input, HttpContext context, IApplyEmailService apply,
            CancellationToken ct) =>
        {
            var result = await apply.SendAsync(Sub(context), id, new ApplySendInput(input.To, input.Subject, input.Body), ct);
            return result.Status switch
            {
                ApplySendStatus.Sent => Results.Ok(new { messageId = result.MessageId, status = "applied" }),
                ApplySendStatus.Invalid => Results.ValidationProblem(result.Errors!.ToDictionary(e => e.Key, e => e.Value)),
                ApplySendStatus.JobNotFound => Results.NotFound(),
                ApplySendStatus.AccountInactive => Results.Forbid(),
                ApplySendStatus.NotReady => Problem(StatusCodes.Status409Conflict, "apply_not_ready",
                    "Chưa đủ thông tin để gửi. Kiểm tra họ tên, CV và kết nối Gmail.", result.Missing),
                ApplySendStatus.DailyLimit => Problem(StatusCodes.Status429TooManyRequests, "apply_daily_limit",
                    $"Bạn đã gửi {ApplyEmailService.DailyLimit} thư hôm nay. Hãy thử lại vào ngày mai."),
                ApplySendStatus.Reconnect => Problem(StatusCodes.Status409Conflict, "gmail_reconnect",
                    "Gmail cần được kết nối lại trước khi gửi.", result.Missing),
                _ => Problem(StatusCodes.Status502BadGateway, "gmail_send_failed",
                    "Gmail chưa gửi được thư. Vui lòng thử lại sau.")
            };
        })
            .WithSummary("Gửi thư ứng tuyển qua Gmail của người dùng")
            .WithDescription("Gửi đúng nội dung người dùng đã xem và sửa, kèm CV. Tối đa 20 thư mỗi ngày. Gửi xong tin được đánh dấu đã ứng tuyển.");
    }

    private static string Sub(HttpContext context) => context.User.Sub();

    private static async Task<IResult> AsAccount(HttpContext context, IJobUserStatusService users, CancellationToken ct,
        Func<Guid, Task<IResult>> action) =>
        await users.AccountIdAsync(Sub(context), ct) is Guid id ? await action(id) : Results.Forbid();

    private static IResult NotConfigured(string what) => Problem(StatusCodes.Status503ServiceUnavailable,
        "apply_not_configured", $"Hệ thống chưa cấu hình {what}. Vui lòng liên hệ quản trị viên.");

    private static IResult Problem(int status, string code, string message, IReadOnlyList<string>? missing = null) =>
        Results.Json(new { code, message, missing }, statusCode: status);
}
