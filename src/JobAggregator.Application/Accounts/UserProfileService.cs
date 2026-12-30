using JobAggregator.Application.Catalog;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Accounts;

/// <summary>The profile form as the client sends it. A null <paramref name="FullName"/> keeps the stored name.</summary>
public sealed record ProfileInput(string[]? DesiredOccupations, string? Skills, string? Province,
    string? District, string? PreferredShifts, long? SalaryMinVnd, long? SalaryMaxVnd, string? SalaryPeriod,
    string? FullName = null);

/// <summary>The stored profile. Desired occupations are catalog labels.</summary>
public sealed record ProfileFields(string[] DesiredOccupations, string? Skills, string? Province, string? District,
    string? PreferredShifts, long? SalaryMinVnd, long? SalaryMaxVnd, string? SalaryPeriod, string? FullName);

/// <summary>The profile plus the occupation labels the form can offer (the catch-all "Nghề nghiệp khác" is left out).</summary>
public sealed record ProfileView(bool CanEdit, string[] OccupationCatalog, ProfileFields? Profile);

public enum ProfileSave
{
    Saved,
    /// <summary>The caller has no active account.</summary>
    AccountInactive,
    /// <summary>One or more fields are wrong; see the errors, keyed by field.</summary>
    Invalid
}

public sealed record ProfileSaveResult(ProfileSave Status, ProfileView? Profile = null,
    Dictionary<string, string[]>? Errors = null);

public sealed record FullNameSaveResult(ProfileSave Status, string? FullName = null,
    Dictionary<string, string[]>? Errors = null);

/// <summary>
/// The job-search profile. Every active account can read and save its own. It feeds the home page's
/// "Lọc theo hồ sơ". Desired occupations are catalog labels (OccupationCatalog), stored in the DesiredJobTitle
/// column joined by "; ".
/// </summary>
public interface IUserProfileService
{
    /// <summary>The caller's profile and the labels the form offers, or null without an account.</summary>
    Task<ProfileView?> ReadAsync(string sub, CancellationToken ct);

    Task<ProfileSaveResult> SaveAsync(string sub, ProfileInput input, CancellationToken ct);

    /// <summary>Saves only the full name used in application emails (empty clears it).</summary>
    Task<FullNameSaveResult> SaveFullNameAsync(string sub, string? fullName, CancellationToken ct);
}

/// <inheritdoc cref="IUserProfileService"/>
public sealed class UserProfileService(IAccountRepository accounts) : IUserProfileService
{
    private const int MaxOccupations = 10;
    private const string OccupationSeparator = "; ";
    private const int MaxFullNameLength = 100;
    private const long MaxSalaryVnd = 1_000_000_000;
    private const string TemplateCharactersMessage = "Họ tên không được chứa ký tự { } < >.";

    /// <summary>The caller's profile, or null when the caller has no active account.</summary>
    public async Task<ProfileView?> ReadAsync(string sub, CancellationToken ct)
    {
        if (await AccountIdAsync(sub, ct) is not { } accountId) return null;
        var row = await accounts.FindProfileAsync(accountId, ct);
        return View(row);
    }

    /// <summary>Saves the whole form. Fields the client leaves out are cleared, except the full name.</summary>
    public async Task<ProfileSaveResult> SaveAsync(string sub, ProfileInput input, CancellationToken ct)
    {
        var accountId = await AccountIdAsync(sub, ct);
        var now = DateTime.UtcNow;
        if (accountId is null) return new ProfileSaveResult(ProfileSave.AccountInactive);
        // A client that does not send fullName (older builds) keeps the stored name; "" clears it.
        var keepName = input.FullName is null;

        input = input with
        {
            Skills = Trim(input.Skills), Province = Trim(input.Province), District = Trim(input.District),
            PreferredShifts = Trim(input.PreferredShifts), SalaryPeriod = Trim(input.SalaryPeriod),
            FullName = input.FullName is null ? null : OneLine(input.FullName)
        };
        var errors = Validate(input, out var occupations);
        if (errors.Count > 0) return new ProfileSaveResult(ProfileSave.Invalid, Errors: errors);
        var occupationText = string.Join(OccupationSeparator, occupations);

        // ExperienceMonths is no longer part of the profile, so it is cleared.
        await accounts.SaveProfileAsync(new UserProfile
        {
            AppUserId = accountId.Value, DesiredJobTitle = occupationText, Skills = input.Skills, ExperienceMonths = null,
            Province = input.Province, District = input.District, PreferredShifts = input.PreferredShifts,
            SalaryMinVnd = input.SalaryMinVnd, SalaryMaxVnd = input.SalaryMaxVnd, SalaryPeriod = input.SalaryPeriod,
            FullName = input.FullName, CreatedAt = now, UpdatedAt = now
        }, keepName, ct);
        var row = await accounts.FindProfileAsync(accountId.Value, ct)
            ?? throw new InvalidOperationException("The profile was saved but could not be read back.");
        return new ProfileSaveResult(ProfileSave.Saved, View(row));
    }

    /// <summary>Changes only the name used when applying by email; the rest of the profile stays. Blank clears it.</summary>
    public async Task<FullNameSaveResult> SaveFullNameAsync(string sub, string? fullName, CancellationToken ct)
    {
        if (await AccountIdAsync(sub, ct) is not { } accountId) return new FullNameSaveResult(ProfileSave.AccountInactive);
        var name = OneLine(fullName ?? "");
        var error = name?.Length > MaxFullNameLength ? TooLong(MaxFullNameLength)
            : HasTemplateCharacters(name) ? TemplateCharactersMessage : null;
        if (error is not null)
            return new FullNameSaveResult(ProfileSave.Invalid, Errors: new() { ["fullName"] = [error] });
        var now = DateTime.UtcNow;
        await accounts.SaveFullNameAsync(accountId, name, now, ct);
        return new FullNameSaveResult(ProfileSave.Saved, name);
    }

    private static ProfileView View(UserProfile? row) => new(
        true,
        OccupationCatalog.Names.Where(name => name != OccupationCatalog.Fallback).ToArray(),
        row is null ? null : new ProfileFields(SplitOccupations(row.DesiredJobTitle), row.Skills, row.Province,
            row.District, row.PreferredShifts, row.SalaryMinVnd, row.SalaryMaxVnd, row.SalaryPeriod, row.FullName));

    /// <summary>Catalog labels stored in the column. Free text saved before occupations became a list is dropped.</summary>
    private static string[] SplitOccupations(string? stored) =>
        (stored ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(OccupationCatalog.Canonicalize).OfType<string>().Distinct().ToArray();

    private Task<Guid?> AccountIdAsync(string sub, CancellationToken ct) => accounts.FindActiveIdAsync(sub, ct);

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>One line with single spaces: the name goes into email subjects ({{ho_ten}}). Blank gives null.</summary>
    private static string? OneLine(string value) =>
        Trim(string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    private static string TooLong(int max) => $"Nhập tối đa {max} ký tự.";

    /// <summary>The characters { } &lt; &gt; would break the letter template the name is put into.</summary>
    private static bool HasTemplateCharacters(string? name) => name?.Any(c => c is '{' or '}' or '<' or '>') == true;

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
        CheckLength("fullName", input.FullName, MaxFullNameLength);
        if (HasTemplateCharacters(input.FullName)) errors["fullName"] = [TemplateCharactersMessage];
        CheckLength("province", input.Province, 100);
        CheckLength("district", input.District, 100);
        CheckLength("preferredShifts", input.PreferredShifts, 150);
        if (input.SalaryMinVnd is < 0 or > MaxSalaryVnd) errors["salaryMinVnd"] = ["Nhập mức lương từ 0 đến 1 tỷ đồng."];
        if (input.SalaryMaxVnd is < 0 or > MaxSalaryVnd) errors["salaryMaxVnd"] = ["Nhập mức lương từ 0 đến 1 tỷ đồng."];
        if (input.SalaryMinVnd > input.SalaryMaxVnd) errors["salaryMaxVnd"] = ["Lương tối đa phải bằng hoặc lớn hơn lương tối thiểu."];
        if ((input.SalaryMinVnd.HasValue || input.SalaryMaxVnd.HasValue || input.SalaryPeriod is not null)
            && input.SalaryPeriod is not ("hour" or "month"))
            errors["salaryPeriod"] = ["Chọn kỳ trả lương theo giờ hoặc theo tháng."];
        return errors;

        void CheckLength(string field, string? value, int max)
        {
            if (value?.Length > max) errors[field] = [TooLong(max)];
        }
    }
}
