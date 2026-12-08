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

    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> filter)
    {
        var filterArray = filter.ToArray();
        return j => filterArray.Length == 0 || j.ExperienceLevel == null || filterArray.Contains(j.ExperienceLevel);
    }
}
