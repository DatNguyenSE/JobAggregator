using System.Text.RegularExpressions;

namespace JobAggregator.BusinessLogic.Services.ApplyByEmail;

/// <summary>The values a cover letter or subject can use, from the applicant's profile and the job.</summary>
public sealed record ApplyValues(string? FullName, string? CompanyName, string? Position);

public sealed record RenderedText(string Text, IReadOnlyList<string> Missing);

/// <summary>
/// Fills {{ho_ten}}, {{ten_cong_ty}} and {{vi_tri}} in the user's template and the employer's required subject.
/// A known variable without a value becomes empty and is reported, so the user can fill it in before sending.
/// Anything else in braces is left exactly as typed.
/// </summary>
public static class ApplyTemplateRenderer
{
    public const string Name = "ho_ten";
    public const string Company = "ten_cong_ty";
    public const string Position = "vi_tri";
    public static readonly IReadOnlyList<string> Variables = [Name, Company, Position];

    private static readonly Regex Variable = new(@"\{\{\s*([A-Za-z_]+)\s*\}\}", RegexOptions.Compiled);

    public static RenderedText Render(string? template, ApplyValues values)
    {
        var missing = new List<string>();
        var text = Variable.Replace(template ?? "", match =>
        {
            var name = match.Groups[1].Value.ToLowerInvariant();
            var value = name switch
            {
                Name => values.FullName,
                Company => values.CompanyName,
                Position => values.Position,
                _ => null
            };
            if (name is not (Name or Company or Position)) return match.Value;
            if (string.IsNullOrWhiteSpace(value))
            {
                if (!missing.Contains(name)) missing.Add(name);
                return "";
            }
            return value.Trim();
        });
        return new RenderedText(text, missing);
    }

    /// <summary>True when the text still holds one of the known variables, i.e. it was not filled in.</summary>
    public static bool HasVariables(string? text) =>
        text is not null && Variable.Matches(text).Any(match =>
            Variables.Contains(match.Groups[1].Value.ToLowerInvariant()));
}
