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

    public static Expression<Func<JobPost, bool>> Predicate(IReadOnlyCollection<string> filter)
    {
        var filterArray = filter.ToArray();
        return j => filterArray.Length == 0 || j.SeniorityLevel == null || filterArray.Contains(j.SeniorityLevel);
    }
}
