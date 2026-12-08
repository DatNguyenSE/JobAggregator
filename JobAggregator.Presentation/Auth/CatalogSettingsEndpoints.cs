using System.Text.Json;
using JobAggregator.BusinessLogic.Services.Scraping;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation.Auth;

public static class CatalogSettingsEndpoints
{
    public record CatalogSettingsUpdate(int DefaultExpiryDays, int Version, string Reason, int? MaxPostAgeDays = null);

    public static void MapCatalogSettingsAdmin(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin/settings")
            .RequireAuthorization("Admin")
            .WithTags("Admin Management");

        admin.MapGet("/catalog", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.CatalogSettings.AsNoTracking().SingleOrDefaultAsync(ct)
                ?? new CatalogSettings { Version = 0, UpdatedAt = DateTime.UtcNow }))
        .WithSummary("Xem cài đặt thời hạn tin tuyển dụng")
        .WithDescription("Số ngày mặc định tính từ ngày đăng đến lúc một tin không nêu hạn nộp hồ sơ được coi là hết hạn.");

        admin.MapPut("/catalog", async (CatalogSettingsUpdate input, HttpContext context, AppDbContext db) =>
        {
            if (input.DefaultExpiryDays is < CatalogSettings.MinExpiryDays or > CatalogSettings.MaxExpiryDays ||
                string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 500)
                return Results.BadRequest(new
                {
                    message = $"Số ngày phải từ {CatalogSettings.MinExpiryDays} đến {CatalogSettings.MaxExpiryDays} và cần có lý do."
                });

            if (input.MaxPostAgeDays is { } maxAge && !FreshnessPolicy.IsValidMaxPostAge(maxAge))
                return Results.BadRequest(new
                {
                    message = $"Số ngày tối đa của bài đăng phải từ {FreshnessPolicy.MinMaxPostAgeDays} đến {FreshnessPolicy.MaxMaxPostAgeDays}."
                });

            await using var tx = await db.Database.BeginTransactionAsync(context.RequestAborted);
            var row = await db.CatalogSettings.SingleOrDefaultAsync(context.RequestAborted);
            if (row == null)
            {
                row = new CatalogSettings { Version = 0 };
                db.CatalogSettings.Add(row);
            }
            if (row.Version != input.Version)
                return Results.Conflict(new { message = "Cài đặt đã thay đổi. Hãy tải lại." });

            var before = JsonSerializer.Serialize(row);
            row.DefaultExpiryDays = input.DefaultExpiryDays;
            if (input.MaxPostAgeDays is { } newMaxAge) row.MaxPostAgeDays = newMaxAge;
            row.Version++;
            row.UpdatedAt = DateTime.UtcNow;
            db.AdminAudits.Add(PlanAdminEndpoints.Audit(context, "catalog.settings.update", "CatalogSettings",
                input.Reason, before, JsonSerializer.Serialize(row)));
            try
            {
                await db.SaveChangesAsync(context.RequestAborted);
                // Estimated deadlines follow the setting. Deadlines a source stated itself are left alone.
                var days = row.DefaultExpiryDays;
                var recalculated = await db.JobPosts.Where(j => j.ExpiryIsEstimated)
                    .ExecuteUpdateAsync(s => s.SetProperty(j => j.ExpiresAt, j => j.PostedDate.AddDays(days)),
                        context.RequestAborted);
                await tx.CommitAsync(context.RequestAborted);
                return Results.Ok(new { row.Id, row.DefaultExpiryDays, row.MaxPostAgeDays, row.Version, row.UpdatedAt, recalculatedJobs = recalculated });
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict(new { message = "Cài đặt đã thay đổi. Hãy tải lại." });
            }
        })
        .WithSummary("Cập nhật thời hạn tin tuyển dụng")
        .WithDescription("Đổi số ngày mặc định; các tin có hạn ước tính được tính lại ngay, tin có hạn nguồn nêu rõ giữ nguyên.");
    }
}
