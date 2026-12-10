using System.Linq.Expressions;
using System.Text.RegularExpressions;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Matching;

/// <summary>
/// "Kỹ năng": a job matches when it mentions ANY of the user's skills as a phrase in its title, roles,
/// requirements or description (case-insensitive). Filler such as "thành thạo" or "tốt" is dropped first, so
/// "Thành thạo Excel" looks for "excel" and "Giao tiếp tốt" looks for "giao tiếp".
/// </summary>
public static class SkillPhrases
{
    public const int MaxPhrases = 10;

    private static readonly string[] LeadingFiller =
    [
        "sử dụng thành thạo", "thành thạo", "thông thạo", "kỹ năng", "khả năng", "kinh nghiệm", "am hiểu",
        "hiểu biết", "giỏi", "biết", "có",
    ];

    private static readonly string[] TrailingFiller = ["thành thạo", "nâng cao", "cơ bản", "tốt", "khá", "giỏi"];

    /// <summary>Lower-case phrases without filler: distinct, at least two characters, at most <see cref="MaxPhrases"/>.</summary>
    public static string[] Normalize(IEnumerable<string?>? skills)
    {
        var phrases = new List<string>();
        foreach (var raw in skills ?? [])
        {
            var phrase = Clean(raw);
            if (phrase.Length >= 2 && !phrases.Contains(phrase)) phrases.Add(phrase);
            if (phrases.Count == MaxPhrases) break;
        }
        return phrases.ToArray();
    }

    /// <summary>True when any phrase appears in the text. Used by tests and for single-row checks.</summary>
    public static bool Matches(IReadOnlyCollection<string> phrases, params string?[] texts) =>
        phrases.Any(p => texts.Any(t => (t ?? "").ToLowerInvariant().Contains(p)));

    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> phrases) =>
        PredicateBuilder.AnyOf(phrases.Select(One));

    private static Expression<Func<JobPost, bool>> One(string phrase) => j =>
        j.Title.ToLower().Contains(phrase)
        || (j.Requirements ?? "").ToLower().Contains(phrase)
        || (j.JobInfo ?? "").ToLower().Contains(phrase)
        || j.Roles.Any(role => role.ToLower().Contains(phrase));

    private static string Clean(string? raw)
    {
        var text = Regex.Replace((raw ?? "").ToLowerInvariant().Trim(), @"\s+", " ");
        var original = text;
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var filler in LeadingFiller)
            {
                if (text.StartsWith(filler + " ", StringComparison.Ordinal))
                {
                    text = text[(filler.Length + 1)..];
                    changed = true;
                }
            }
            foreach (var filler in TrailingFiller)
            {
                if (text.EndsWith(" " + filler, StringComparison.Ordinal))
                {
                    text = text[..^(filler.Length + 1)];
                    changed = true;
                }
            }
        }
        // Never reduce a skill to nothing: "Excel cơ bản" keeps "excel", but a lone filler word is kept as typed.
        return text.Length >= 2 ? text : original;
    }
}
