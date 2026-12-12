using JobAggregator.BusinessLogic.Services.Scrapers;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// The job-search profile. Every active account can read and save it. It feeds the home page's "Lọc theo hồ sơ".
/// Desired occupations are catalog labels (OccupationCatalog). They are stored in the existing DesiredJobTitle
/// column, joined by "; ", so no migration is needed.
/// </summary>
internal static class UserProfileEndpoints
{
    private const int MaxOccupations = 10;
    private const string OccupationSeparator = "; ";

    internal sealed record ProfileInput(string[]? DesiredOccupations, string? Skills, string? Province,
        string? District, string? PreferredShifts, long? SalaryMinVnd, long? SalaryMaxVnd, string? SalaryPeriod,
        string? FullName = null);

    public static void MapUserProfile(this WebApplication app)
    {
        var route = app.MapGroup("/api/account/profile").RequireAuthorization().WithTags("User Profile");
        route.MapGet("", ReadAsync);
        route.MapPut("", SaveAsync);
        route.MapPut("/full-name", SaveNameAsync)
            .WithSummary("Lưu họ tên khi ứng tuyển")
            .WithDescription("Chỉ đổi FullName, giữ nguyên phần còn lại của hồ sơ. Chuỗi rỗng là xóa.");
    }

    internal sealed record NameInput(string? FullName);

    private static async Task<IResult> SaveNameAsync(NameInput input, HttpContext context, AppDbContext db,
        CancellationToken ct)
    {
        var account = await ResolveAccountAsync(context, db, ct);
        if (account is null) return Results.Forbid();
        var name = Trim(string.Join(' ', (input.FullName ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        if (name?.Length > 100) return Results.ValidationProblem(new Dictionary<string, string[]>
            { ["fullName"] = ["Nhập tối đa 100 ký tự."] });
        if (name?.Any(c => c is '{' or '}' or '<' or '>') == true) return Results.ValidationProblem(
            new Dictionary<string, string[]> { ["fullName"] = ["Họ tên không được chứa ký tự { } < >."] });
        var now = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserProfiles" ("AppUserId", "DesiredJobTitle", "FullName", "CreatedAt", "UpdatedAt")
            VALUES ({account.Id}, {""}, {name}, {now}, {now})
            ON CONFLICT ("AppUserId") DO UPDATE SET "FullName" = EXCLUDED."FullName", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);
        return Results.Ok(new { fullName = name });
    }

    private static async Task<IResult> ReadAsync(HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var account = await ResolveAccountAsync(context, db, ct);
        if (account is null) return Results.Forbid();
        var row = await db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(r => r.AppUserId == account.Id, ct);
        return Results.Ok(Response(row));
    }

    private static async Task<IResult> SaveAsync(ProfileInput input, HttpContext context, AppDbContext db,
        CancellationToken ct)
    {
        var account = await ResolveAccountAsync(context, db, ct);
        var now = DateTime.UtcNow;
        if (account is null) return Results.Forbid();
        // A client that does not send fullName (older builds) keeps the stored name; "" clears it.
        var keepName = input.FullName is null;

        input = input with
        {
            Skills = Trim(input.Skills), Province = Trim(input.Province), District = Trim(input.District),
            PreferredShifts = Trim(input.PreferredShifts), SalaryPeriod = Trim(input.SalaryPeriod),
            // One line: the name goes into email subjects ({{ho_ten}}).
            FullName = Trim(input.FullName is null ? null
                : string.Join(' ', input.FullName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
        };
        var errors = Validate(input, out var occupations);
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        var occupationText = string.Join(OccupationSeparator, occupations);

        // ExperienceMonths is no longer part of the profile, so it is cleared.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserProfiles"
                ("AppUserId", "DesiredJobTitle", "Skills", "ExperienceMonths", "Province", "District",
                 "PreferredShifts", "SalaryMinVnd", "SalaryMaxVnd", "SalaryPeriod", "FullName", "CreatedAt", "UpdatedAt")
            VALUES ({account.Id}, {occupationText}, {input.Skills}, {(int?)null},
                {input.Province}, {input.District}, {input.PreferredShifts}, {input.SalaryMinVnd},
                {input.SalaryMaxVnd}, {input.SalaryPeriod}, {input.FullName}, {now}, {now})
            ON CONFLICT ("AppUserId") DO UPDATE SET
                "DesiredJobTitle" = EXCLUDED."DesiredJobTitle", "Skills" = EXCLUDED."Skills",
                "ExperienceMonths" = EXCLUDED."ExperienceMonths", "Province" = EXCLUDED."Province",
                "District" = EXCLUDED."District", "PreferredShifts" = EXCLUDED."PreferredShifts",
                "SalaryMinVnd" = EXCLUDED."SalaryMinVnd", "SalaryMaxVnd" = EXCLUDED."SalaryMaxVnd",
                "SalaryPeriod" = EXCLUDED."SalaryPeriod",
                "FullName" = CASE WHEN {keepName} THEN "UserProfiles"."FullName" ELSE EXCLUDED."FullName" END,
                "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);
        var row = await db.UserProfiles.AsNoTracking().SingleAsync(r => r.AppUserId == account.Id, ct);
        return Results.Ok(Response(row));
    }

    /// <summary>The profile plus the occupation labels the form can offer (the catch-all "Nghề nghiệp khác" is left out).</summary>
    private static object Response(UserProfile? row) => new
    {
        canEdit = true,
        occupationCatalog = OccupationCatalog.Names.Where(name => name != OccupationCatalog.Fallback).ToArray(),
        profile = row is null ? null : new
        {
            desiredOccupations = SplitOccupations(row.DesiredJobTitle),
            row.Skills, row.Province, row.District, row.PreferredShifts,
            row.SalaryMinVnd, row.SalaryMaxVnd, row.SalaryPeriod, row.FullName
        }
    };

    /// <summary>Catalog labels stored in the column. Free text saved before occupations became a list is dropped.</summary>
    private static string[] SplitOccupations(string? stored) =>
        (stored ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(OccupationCatalog.Canonicalize).OfType<string>().Distinct().ToArray();

    private sealed record Account(Guid Id);

    private static Task<Account?> ResolveAccountAsync(HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        return db.AppUsers.AsNoTracking()
            .Where(user => user.CognitoSub == sub && user.Status == AppUserStatus.Active)
            .Select(user => new Account(user.Id))
            .SingleOrDefaultAsync(ct);
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Dictionary<string, string[]> Validate(ProfileInput input, out string[] occupations)
    {
        var errors = new Dictionary<string, string[]>();
        var chosen = (input.DesiredOccupations ?? []).Where(label => !string.IsNullOrWhiteSpace(label)).ToArray();
        var canonical = chosen.Select(OccupationCatalog.Canonicalize).ToArray();
        if (canonical.Any(label => label is null))
            errors["desiredOccupations"] = ["Có ngành nghề không hợp lệ."];
        else if (canonical.Distinct().Count() > MaxOccupations)
            errors["desiredOccupations"] = [$"Chọn tối đa {MaxOccupations} ngành."];
        occupations = canonical.OfType<string>().Distinct().ToArray();
        CheckLength("skills", input.Skills, 500);
        CheckLength("fullName", input.FullName, 100);
        if (input.FullName?.Any(c => c is '{' or '}' or '<' or '>') == true)
            errors["fullName"] = ["Họ tên không được chứa ký tự { } < >."];
        CheckLength("province", input.Province, 100);
        CheckLength("district", input.District, 100);
        CheckLength("preferredShifts", input.PreferredShifts, 150);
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
