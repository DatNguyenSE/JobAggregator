using JobAggregator.Application.Accounts;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// The job-search profile. Every active account can read and save its own; it feeds the home page's
/// "Lọc theo hồ sơ". The rules are in <see cref="UserProfileService"/>.
/// </summary>
internal static class UserProfileEndpoints
{
    internal sealed record NameInput(string? FullName);

    public static void MapUserProfile(this WebApplication app)
    {
        var route = app.MapGroup("/api/account/profile").RequireAuthorization().WithTags(Swagger.ApiTags.UserProfile);
        route.MapGet("", ReadAsync);
        route.MapPut("", SaveAsync);
        route.MapPut("/full-name", SaveNameAsync)
            .WithSummary("Lưu họ tên khi ứng tuyển")
            .WithDescription("Chỉ đổi FullName, giữ nguyên phần còn lại của hồ sơ. Chuỗi rỗng là xóa.");
    }

    private static async Task<IResult> ReadAsync(HttpContext context, IUserProfileService profiles, CancellationToken ct) =>
        await profiles.ReadAsync(context.User.Sub(), ct) is { } profile ? Results.Ok(profile) : Results.Forbid();

    private static async Task<IResult> SaveAsync(ProfileInput input, HttpContext context, IUserProfileService profiles,
        CancellationToken ct)
    {
        var result = await profiles.SaveAsync(context.User.Sub(), input, ct);
        return result.Status switch
        {
            ProfileSave.Saved => Results.Ok(result.Profile),
            ProfileSave.Invalid => Results.ValidationProblem(result.Errors!),
            _ => Results.Forbid()
        };
    }

    private static async Task<IResult> SaveNameAsync(NameInput input, HttpContext context, IUserProfileService profiles,
        CancellationToken ct)
    {
        var result = await profiles.SaveFullNameAsync(context.User.Sub(), input.FullName, ct);
        return result.Status switch
        {
            ProfileSave.Saved => Results.Ok(new { fullName = result.FullName }),
            ProfileSave.Invalid => Results.ValidationProblem(result.Errors!),
            _ => Results.Forbid()
        };
    }
}
