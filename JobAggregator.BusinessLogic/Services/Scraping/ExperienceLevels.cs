using System.Linq.Expressions;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

public static class ExperienceLevels
{
    public const string NoExperience = "NoExperience";
    public const string UnderOneYear = "UnderOneYear";
    public const string OneToTwoYears = "OneToTwoYears";
    public const string ThreeToFiveYears = "ThreeToFiveYears";
    public const string OverFiveYears = "OverFiveYears";

    public static readonly IReadOnlyList<string> All =
        [NoExperience, UnderOneYear, OneToTwoYears, ThreeToFiveYears, OverFiveYears];

    public static string? FromVieclam24hCode(int code) => code switch
    {
        1 => NoExperience,
        2 => UnderOneYear,
        3 or 4 => OneToTwoYears,
        >= 5 and <= 7 => ThreeToFiveYears,
        _ => null
    };

    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : All.FirstOrDefault(x => string.Equals(x, value.Trim(), StringComparison.OrdinalIgnoreCase));

    public static bool Matches(string? level, IReadOnlyCollection<string> filter) =>
        filter.Count == 0 || level is null || filter.Contains(level);

    /// <summary>
    /// What the Vieclam24h scraper wrote to <c>JobPost.Experience</c> for each level. Rows saved before
    /// <c>ExperienceLevel</c> existed only have this text, so browsing reads it for that source.
    /// </summary>
    private static string[] Vieclam24hTexts(string level) => level switch
    {
        NoExperience => ["Chưa có kinh nghiệm"],
        UnderOneYear => ["Dưới 1 năm"],
        OneToTwoYears => ["1 năm", "2 năm"],
        ThreeToFiveYears => ["3 năm", "4 năm", "5 năm"],
        _ => []
    };

    /// <summary>
    /// Browsing the stored catalog: keep only jobs known to be at one of the chosen levels. Unlike
    /// <see cref="Matches"/>, which lets unknown levels through while scraping, a job with no level does
    /// not pass here, so the filter never shows unrelated jobs.
    /// </summary>
    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> filter)
    {
        var levels = filter.ToArray();
        if (levels.Length == 0) return j => true;
        var legacyTexts = levels.SelectMany(Vieclam24hTexts).ToArray();
        return j => levels.Contains(j.ExperienceLevel!)
            || (j.ExperienceLevel == null && j.Platform.ToLower() == "vieclam24h" && legacyTexts.Contains(j.Experience!));
    }
}
