using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace JobAggregator.Presentation.Auth;

public static class AccountSecurityEndpoints
{
    public record StartLink(string IdToken);
    public record CompleteLink(string Ticket, string IdToken);
    private static string OriginalSub(HttpContext context) =>
        context.User.FindFirst("identity_sub")?.Value ?? context.User.FindFirst("sub")!.Value;
    private static IResult Conflict(string message) => Results.Conflict(new { code = "account_link_conflict", message });

    public static void MapAccountSecurity(this WebApplication app)
    {
        var routes = app.MapGroup("/api/account")
            .RequireAuthorization()
            .WithTags("Account Security");

        routes.MapGet("/security", async (HttpContext context, AppDbContext db, CancellationToken ct) =>
        {
            var sub = context.User.FindFirst("sub")!.Value;
            var user = await db.AppUsers.AsNoTracking().SingleOrDefaultAsync(x => x.CognitoSub == sub, ct);
            return Results.Ok(new {
                googleLinked = user != null && await db.AccountIdentities.AnyAsync(x => x.AppUserId == user.Id, ct),
                linkedLogin = context.User.HasClaim(x => x.Type == "identity_sub")
            });
        })
        .WithSummary("Kiểm tra trạng thái liên kết tài khoản")
        .WithDescription("Kiểm tra xem tài khoản hiện tại đã liên kết với Google hay chưa và thông tin đăng nhập liên kết.");

        routes.MapPost("/link/start", async (StartLink input, HttpContext context, AppDbContext db, IdentityProofValidator proofs, CancellationToken ct) =>
        {
            var sub = OriginalSub(context);
            try { await proofs.ValidateAsync(input.IdToken, sub, false, DateTime.UtcNow.AddMinutes(-5), ct); }
            catch (Exception ex) when (ex is SecurityTokenException or JsonException or ArgumentException)
            { return Conflict("Hãy đăng xuất, đăng nhập lại bằng email và mật khẩu rồi liên kết trong vòng 5 phút."); }
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(763412901)", ct);
            var user = await db.AppUsers.SingleOrDefaultAsync(x => x.CognitoSub == sub && x.Status == AppUserStatus.Active, ct);
            if (user == null) return Results.Forbid();
            if (await db.AccountIdentities.AnyAsync(x => x.AppUserId == user.Id || x.CognitoSub == sub, ct))
                return Conflict("Tài khoản này đã có liên kết Google.");
            var now = DateTime.UtcNow;
            // Expired requests and prior pending attempts cannot accumulate or remain usable.
            await db.AccountLinkRequests.Where(x => x.ExpiresAt < now || (x.AppUserId == user.Id && x.CompletedBySub == null)).ExecuteDeleteAsync(ct);
            var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            db.AccountLinkRequests.Add(new AccountLinkRequest {
                TicketHash = Hash(ticket), AppUserId = user.Id, CreatedAt = now, ExpiresAt = now.AddMinutes(5)
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { ticket, expiresAt = now.AddMinutes(5) });
        })
        .WithSummary("Bắt đầu quá trình liên kết Google")
        .WithDescription("Xác thực IdToken email hiện tại và tạo ticket liên kết có hiệu lực trong 5 phút.");

        routes.MapPost("/link/complete", async (CompleteLink input, HttpContext context, AppDbContext db, IdentityProofValidator proofs, CancellationToken ct) =>
        {
            if (input.Ticket == null || input.Ticket.Length != 64 || !input.Ticket.All(Uri.IsHexDigit))
                return Results.BadRequest(new { message = "Yêu cầu liên kết không hợp lệ." });
            var sourceSub = OriginalSub(context);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Same lock as scrape creation: ownership cannot move midway through a new run.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(763412901)", ct);
            var hash = Hash(input.Ticket);
            var request = await db.AccountLinkRequests.SingleOrDefaultAsync(x => x.TicketHash == hash, ct);
            if (request == null || request.ExpiresAt <= DateTime.UtcNow)
                return Conflict("Yêu cầu liên kết đã hết hạn. Hãy bắt đầu lại từ tài khoản email.");
            var target = await db.AppUsers.SingleAsync(x => x.Id == request.AppUserId, ct);
            if (target.Status != AppUserStatus.Active || target.CognitoSub == sourceSub) return Results.Forbid();
            var source = await db.AppUsers.SingleOrDefaultAsync(x => x.CognitoSub == sourceSub, ct);
            if (source?.Status == AppUserStatus.Suspended || context.User.IsInRole("Admin")) return Results.Forbid();
            
            // Check for data conflicts early so the user gets a meaningful error
            if (await db.ScrapeRuns.AnyAsync(x => x.OwnerId == sourceSub, ct) ||
                (source != null && (await db.UserSubscriptions.AnyAsync(x => x.AppUserId == source.Id, ct) ||
                    await db.FacebookGroupDailyUsages.AnyAsync(x => x.AppUserId == source.Id, ct) ||
                    await db.UserProfiles.AnyAsync(x => x.AppUserId == source.Id && x.DesiredJobTitle != "", ct) ||
                    await db.AccountIdentities.AnyAsync(x => x.AppUserId == source.Id, ct))) ||
                await db.AdminAudits.AnyAsync(x => x.ActorSub == sourceSub, ct))
                return Conflict("Tài khoản Google này đã có gói Pro hoặc dữ liệu riêng. Không thể gộp chung; dữ liệu hai bên được giữ nguyên.");
                
            if (await db.AccountIdentities.AnyAsync(x => x.CognitoSub == sourceSub || x.AppUserId == target.Id, ct))
                return Conflict("Một trong hai tài khoản đã được liên kết từ trước. Hãy tải lại trang tài khoản.");

            // Now validate that the user actually performed a fresh login to authorize the link
            try { await proofs.ValidateAsync(input.IdToken, sourceSub, true, request.CreatedAt.AddSeconds(-30), ct); }
            catch (Exception ex) when (ex is SecurityTokenException or JsonException or ArgumentException)
            { return Conflict("Cần đăng nhập Google mới để xác nhận liên kết. Hãy bắt đầu lại."); }
            
            if (request.CompletedBySub != null)
                return request.CompletedBySub == sourceSub ? Results.Ok(new { linked = true }) : Results.Forbid();

            if (source != null) {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({source.Id.ToString()}, 0))", ct);
            }
            db.AccountIdentities.Add(new AccountIdentity { CognitoSub = sourceSub, AppUserId = target.Id });
            request.CompletedBySub = sourceSub;
            db.AdminAudits.Add(new AdminAudit {
                ActorSub = sourceSub, Action = "account.google.link", Target = target.Id.ToString(),
                Reason = "Người dùng xác thực tài khoản email và Google, xác nhận liên kết.",
                BeforeJson = "{}", AfterJson = JsonSerializer.Serialize(new { provider = "Google", sourceSub })
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { linked = true });
        })
        .WithSummary("Hoàn tất liên kết với tài khoản Google")
        .WithDescription("Xác thực IdToken Google và ticket để hợp nhất định danh người dùng.");
    }
    private static string Hash(string ticket) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)));
}
