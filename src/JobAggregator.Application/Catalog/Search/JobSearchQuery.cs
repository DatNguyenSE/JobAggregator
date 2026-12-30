using JobAggregator.Domain.Entities;
using JobAggregator.Application.Locations;
using System.Linq.Expressions;
using System.Text.RegularExpressions;

namespace JobAggregator.Application.Catalog.Search;

public static class JobSearchQuery
{
    // Gom các cách viết phổ biến của tỉnh/thành để input khớp dữ liệu nguồn (xem LocationCatalog).
    public static string[] ProvinceAliases(string province) => LocationCatalog.MatchNames(province);
    // occupation: an exact (already canonical) catalog label.
    // activeAt: hide jobs whose application deadline is before this instant.
    public static IQueryable<JobPost> Apply(IQueryable<JobPost> jobs, string keyword, string location,
        string jobType, DateTime? freshSince, string[]? sources, string? occupation = null, DateTime? activeAt = null,
        IReadOnlyList<Expression<Func<JobPost, bool>>>? extraFilters = null) =>
        Filters(keyword, location, jobType, freshSince, sources, occupation, activeAt, extraFilters)
            .Aggregate(jobs, (query, filter) => query.Where(filter));

    /// <summary>
    /// The same conditions as <see cref="Apply"/>, as a list of expressions that must all hold: the form a
    /// <see cref="JobSearchSpecification"/> carries to the repository.
    /// </summary>
    public static List<Expression<Func<JobPost, bool>>> Filters(string keyword, string location,
        string jobType, DateTime? freshSince, string[]? sources, string? occupation = null, DateTime? activeAt = null,
        IReadOnlyList<Expression<Func<JobPost, bool>>>? extraFilters = null)
    {
        var jobs = new List<Expression<Func<JobPost, bool>>>();
        // Dùng chung cho truy vấn DB và kiểm tra candidate vừa được scraper tạo.
        var key = keyword.Trim().ToLowerInvariant();
        // Search terms stored with a job preserve source search semantics (e.g. sale / kinh doanh).
        jobs.Add(j => j.Title.ToLower().Contains(key) || j.Roles.Any(role => role.ToLower().Contains(key))
            || (j.EmployerName ?? "").ToLower().Contains(key)
            || j.Occupations.Any(label => label.ToLower().Contains(key)) || j.SearchKeyword.Keyword.ToLower() == key);
        // LastScrapedAt xác định độ mới; CreatedAt hỗ trợ record cũ chưa có LastScrapedAt.
        if (freshSince.HasValue) jobs.Add(j => (j.LastScrapedAt ?? j.CreatedAt) >= freshSince.Value);
        if (!string.IsNullOrWhiteSpace(occupation)) jobs.Add(j => j.Occupations.Contains(occupation));
        if (activeAt.HasValue) jobs.Add(j => j.ExpiresAt == null || j.ExpiresAt >= activeAt.Value);
        if (sources?.Length > 0)
        {
            // Stored names are lower case (CK_JobPosts_Platform_Lowercase), so the column is compared as it is.
            var platforms = sources.Select(Platforms.Normalize).ToArray();
            jobs.Add(j => platforms.Contains(j.Platform));
        }
        var parts = (location ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 0 && !parts[^1].Equals("Toàn quốc", StringComparison.OrdinalIgnoreCase))
        {
            // The province: the structured value (and old provinces merged into it in 2025), or, when the post is
            // not tagged with another province, any place name of the area in its address text. Facebook posts
            // often say only "Rạch Giá" or "An Giang (Kiên Giang cũ)".
            var areaNames = LocationCatalog.Area(parts[^1]).SelectMany(ProvinceAliases).Distinct().ToArray();
            var others = LocationCatalog.OtherProvinces(parts[^1]);
            var terms = LocationCatalog.Terms(parts[^1]);
            Expression<Func<JobPost, bool>> inArea = j => j.Locations.Any(l => areaNames.Contains((l.Province ?? "").ToLower())) ||
                (!j.Locations.Any(l => others.Contains((l.Province ?? "").ToLower())) &&
                 (j.Locations.Any(l => terms.Any(t => ((l.Province ?? "") + " " + (l.District ?? "") + " " + (l.ExactAddress ?? "")).ToLower().Contains(t))) ||
                  terms.Any(t => (j.Location ?? "").ToLower().Contains(t))));
            if (parts.Length == 1)
            {
                jobs.Add(inArea);
            }
            else
            {
                var provinces = ProvinceAliases(parts[^1]);
                var district = Regex.Replace(parts[0].ToLowerInvariant(), @"^(thành phố|thị xã|huyện|quận)\s+", "");
                var districts = new[] { district, "quận " + district, "huyện " + district, "thị xã " + district, "thành phố " + district };
                // Words searched in free text. The bare name only when it is a real word: "1" from "Quận 1" would
                // match any house number. A word must end at a space, comma, semicolon or ")" so that "quận 1" is
                // not found inside "quận 10".
                var textNames = districts.Skip(district.Length >= 4 && district.Any(char.IsLetter) ? 0 : 1).ToArray();
                // Structured: province and district on the SAME JobLocation, so two addresses are not mixed up.
                Expression<Func<JobPost, bool>> structured = j => j.Locations.Any(l =>
                    provinces.Contains((l.Province ?? "").ToLower()) && districts.Contains((l.District ?? "").ToLower()));
                // Free text: inside the province's area (above) and the district named in an address.
                Expression<Func<JobPost, bool>> named = j =>
                    j.Locations.Any(l => textNames.Any(d =>
                        ((l.Province ?? "") + " " + (l.District ?? "") + " " + (l.ExactAddress ?? "") + " ").ToLower().Contains(d + " ") ||
                        ((l.Province ?? "") + " " + (l.District ?? "") + " " + (l.ExactAddress ?? "") + ",").ToLower().Contains(d + ",") ||
                        ((l.Province ?? "") + " " + (l.District ?? "") + " " + (l.ExactAddress ?? "") + ")").ToLower().Contains(d + ")"))) ||
                    textNames.Any(d => ((j.Location ?? "") + " ").ToLower().Contains(d + " ") ||
                        ((j.Location ?? "") + ",").ToLower().Contains(d + ",") ||
                        ((j.Location ?? "") + ";").ToLower().Contains(d + ";") ||
                        ((j.Location ?? "") + ")").ToLower().Contains(d + ")"));
                jobs.Add(Or(structured, And(inArea, named)));
            }
        }
        if (!string.IsNullOrWhiteSpace(jobType) && !string.Equals(jobType, "string", StringComparison.OrdinalIgnoreCase))
        {
            var type = jobType.ToLowerInvariant();
            var localized = type == "part-time" ? "bán thời gian" : type == "full-time" ? "toàn thời gian" : type;
            jobs.Add(j => (j.WorkingFormat ?? "").ToLower() == type || (j.WorkingFormat ?? "").ToLower() == localized);
        }
        // Caller-supplied predicates (e.g. experience/seniority from the search service), AND-combined.
        if (extraFilters != null)
            jobs.AddRange(extraFilters);
        return jobs;
    }

    // Join two predicates into one EF Core can still translate (one shared parameter, no Invoke).
    private static Expression<Func<JobPost, bool>> Or(Expression<Func<JobPost, bool>> a, Expression<Func<JobPost, bool>> b) =>
        Join(a, b, Expression.OrElse);
    private static Expression<Func<JobPost, bool>> And(Expression<Func<JobPost, bool>> a, Expression<Func<JobPost, bool>> b) =>
        Join(a, b, Expression.AndAlso);
    private static Expression<Func<JobPost, bool>> Join(Expression<Func<JobPost, bool>> a, Expression<Func<JobPost, bool>> b,
        Func<Expression, Expression, BinaryExpression> join)
    {
        var parameter = Expression.Parameter(typeof(JobPost), "j");
        return Expression.Lambda<Func<JobPost, bool>>(
            join(new Rebind(a.Parameters[0], parameter).Visit(a.Body)!, new Rebind(b.Parameters[0], parameter).Visit(b.Body)!), parameter);
    }
    private sealed class Rebind(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
