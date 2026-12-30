using JobAggregator.Application.Admin;
using JobAggregator.Application.Scraping;
using JobAggregator.Domain.Entities;
using JobAggregator.Presentation.Http;
using JobAggregator.Presentation.Swagger;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// The catalog settings an administrator can tune: how long a job without a stated deadline stays open, and how
/// old a Facebook post may be to be considered at all. The rules are in <see cref="CatalogSettingsService"/>.
/// </summary>
public static class CatalogSettingsEndpoints
{
    public record CatalogSettingsUpdate(int DefaultExpiryDays, int Version, string Reason, int? MaxPostAgeDays = null);

    public static void MapCatalogSettingsAdmin(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin/settings")
            .RequireAuthorization(CognitoAuthentication.AdminPolicy)
            .WithTags(ApiTags.Admin);

        admin.MapGet("/catalog", async (ICatalogSettingsService settings, CancellationToken ct) =>
                Results.Ok(await settings.ReadAsync(ct)))
            .WithSummary("Xem cài đặt thời hạn tin tuyển dụng")
            .WithDescription("Số ngày mặc định tính từ ngày đăng đến lúc một tin không nêu hạn nộp hồ sơ được coi là hết hạn.");

        admin.MapPut("/catalog", UpdateAsync)
            .WithSummary("Cập nhật thời hạn tin tuyển dụng")
            .WithDescription("Đổi số ngày mặc định; các tin có hạn ước tính được tính lại ngay, tin có hạn nguồn nêu rõ giữ nguyên.");
    }

    private static async Task<IResult> UpdateAsync(CatalogSettingsUpdate input, HttpContext context, ICatalogSettingsService settings)
    {
        var result = await settings.UpdateAsync(context.User.Sub(), input.DefaultExpiryDays, input.MaxPostAgeDays, input.Version,
            input.Reason, context.RequestAborted);
        return result.Outcome switch
        {
            SettingsChange.Changed => Results.Ok(result.Settings),
            SettingsChange.InvalidExpiryOrReason => ApiErrors.Invalid(
                $"Số ngày phải từ {CatalogSettings.MinExpiryDays} đến {CatalogSettings.MaxExpiryDays} và cần có lý do."),
            SettingsChange.InvalidMaxPostAge => ApiErrors.Invalid(
                $"Số ngày tối đa của bài đăng phải từ {FreshnessPolicy.MinMaxPostAgeDays} đến {FreshnessPolicy.MaxMaxPostAgeDays}."),
            _ => ApiErrors.Stale("Cài đặt đã thay đổi. Hãy tải lại.")
        };
    }
}
