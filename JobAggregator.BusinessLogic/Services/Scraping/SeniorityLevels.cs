using System.Linq.Expressions;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

public static class SeniorityLevels
{
    public const string Intern = "Intern";
    public const string Fresher = "Fresher";
    public const string Junior = "Junior";
    public const string Middle = "Middle";
    public const string Senior = "Senior";
    public const string Lead = "Lead";

    public static readonly IReadOnlyList<string> All = [Intern, Fresher, Junior, Middle, Senior, Lead];

    public static string? FromVieclam24hWorkMethod(int workMethod) => workMethod == 3 ? Intern : null;

    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : All.FirstOrDefault(x => string.Equals(x, value.Trim(), StringComparison.OrdinalIgnoreCase));

    public static bool Matches(string? level, IReadOnlyCollection<string> filter) =>
        filter.Count == 0 || level is null || filter.Contains(level);

    /// <summary>
    /// Browsing the stored catalog: keep only jobs known to be at one of the chosen levels. Unlike
    /// <see cref="Matches"/>, a job with no level does not pass here.
    /// </summary>
    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> filter)
    {
        var levels = filter.ToArray();
        if (levels.Length == 0) return j => true;
        return j => levels.Contains(j.SeniorityLevel!);
    }
}
