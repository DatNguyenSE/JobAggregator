using JobAggregator.BusinessLogic.Services;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation.Auth;

internal static class UserProfileEndpoints
{
    internal sealed record ProfileInput(string? DesiredJobTitle, string? Skills, int? ExperienceMonths,
        string? Province, string? District, string? PreferredShifts, long? SalaryMinVnd,
        long? SalaryMaxVnd, string? SalaryPeriod);

    public static void MapUserProfile(this WebApplication app)
    {
        var route = app.MapGroup("/api/account/profile").RequireAuthorization().WithTags("User Profile");
        route.MapGet("", ReadAsync);
        route.MapPut("", SaveAsync);
    }

    private static async Task<IResult> ReadAsync(HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var account = await ResolveAccountAsync(context, db, ct);
        if (account is null) return Results.Forbid();
        return Results.Ok(new
        {
            canEdit = ProAccess.Active(account.Subscription, DateTime.UtcNow),
            profile = await db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(row => row.AppUserId == account.Id, ct)
        });
    }

    private static async Task<IResult> SaveAsync(ProfileInput input, HttpContext context, AppDbContext db,
        CancellationToken ct)
    {
        var account = await ResolveAccountAsync(context, db, ct);
        var now = DateTime.UtcNow;
        if (account is null || !ProAccess.Active(account.Subscription, now))
            return Results.Json(new { message = "Bạn cần gói Pro còn hiệu lực để chỉnh sửa hồ sơ." }, statusCode: 403);

        input = input with
        {
            DesiredJobTitle = Trim(input.DesiredJobTitle), Skills = Trim(input.Skills),
            Province = Trim(input.Province), District = Trim(input.District),
            PreferredShifts = Trim(input.PreferredShifts), SalaryPeriod = Trim(input.SalaryPeriod)
        };
        var errors = Validate(input);
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserProfiles"
                ("AppUserId", "DesiredJobTitle", "Skills", "ExperienceMonths", "Province", "District",
                 "PreferredShifts", "SalaryMinVnd", "SalaryMaxVnd", "SalaryPeriod", "CreatedAt", "UpdatedAt")
            VALUES ({account.Id}, {input.DesiredJobTitle}, {input.Skills}, {input.ExperienceMonths},
                {input.Province}, {input.District}, {input.PreferredShifts}, {input.SalaryMinVnd},
                {input.SalaryMaxVnd}, {input.SalaryPeriod}, {now}, {now})
            ON CONFLICT ("AppUserId") DO UPDATE SET
                "DesiredJobTitle" = EXCLUDED."DesiredJobTitle", "Skills" = EXCLUDED."Skills",
                "ExperienceMonths" = EXCLUDED."ExperienceMonths", "Province" = EXCLUDED."Province",
                "District" = EXCLUDED."District", "PreferredShifts" = EXCLUDED."PreferredShifts",
                "SalaryMinVnd" = EXCLUDED."SalaryMinVnd", "SalaryMaxVnd" = EXCLUDED."SalaryMaxVnd",
                "SalaryPeriod" = EXCLUDED."SalaryPeriod", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);
        var profile = await db.UserProfiles.AsNoTracking().SingleAsync(row => row.AppUserId == account.Id, ct);
        return Results.Ok(new { canEdit = true, profile });
    }

    private sealed record Account(Guid Id, UserSubscription? Subscription);

    private static Task<Account?> ResolveAccountAsync(HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        return db.AppUsers.AsNoTracking()
            .Where(user => user.CognitoSub == sub && user.Status == AppUserStatus.Active)
            .Select(user => new Account(user.Id,
                db.UserSubscriptions.FirstOrDefault(subscription => subscription.AppUserId == user.Id)))
            .SingleOrDefaultAsync(ct);
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Dictionary<string, string[]> Validate(ProfileInput input)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.DesiredJobTitle is null) errors["desiredJobTitle"] = ["Nhập nghề mong muốn."];
        CheckLength("desiredJobTitle", input.DesiredJobTitle, 150);
        CheckLength("skills", input.Skills, 500);
        CheckLength("province", input.Province, 100);
        CheckLength("district", input.District, 100);
        CheckLength("preferredShifts", input.PreferredShifts, 150);
        if (input.ExperienceMonths < 0) errors["experienceMonths"] = ["Số tháng kinh nghiệm phải từ 0 trở lên."];
        if (input.SalaryMinVnd is < 0 or > 1_000_000_000) errors["salaryMinVnd"] = ["Nhập mức lương từ 0 đến 1 tỷ đồng."];
        if (input.SalaryMaxVnd is < 0 or > 1_000_000_000) errors["salaryMaxVnd"] = ["Nhập mức lương từ 0 đến 1 tỷ đồng."];
        if (input.SalaryMinVnd > input.SalaryMaxVnd) errors["salaryMaxVnd"] = ["Lương tối đa phải bằng hoặc lớn hơn lương tối thiểu."];
        if ((input.SalaryMinVnd.HasValue || input.SalaryMaxVnd.HasValue || input.SalaryPeriod is not null)
            && input.SalaryPeriod is not ("hour" or "month"))
            errors["salaryPeriod"] = ["Chọn kỳ trả lương theo giờ hoặc theo tháng."];
        return errors;

        void CheckLength(string field, string? value, int max)
        {
            if (value?.Length > max) errors[field] = [$"Nhập tối đa {max} ký tự."];
        }
    }
}
