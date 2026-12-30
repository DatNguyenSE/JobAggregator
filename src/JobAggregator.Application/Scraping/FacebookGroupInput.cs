using System.Globalization;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Scraping;

/// <summary>
/// What a Facebook run asks of the source: the group, the order of its feed, the date filter and how many posts to
/// read. Built before a run is accepted, so invalid criteria are refused early, and again by the fetcher that reads
/// the group (Infrastructure). The keys are the input of the Apify actors.
/// </summary>
public static class FacebookGroupInput
{
    /// <summary>Orders of the group feed the source accepts. Only the chronological one honours a date filter.</summary>
    public static readonly IReadOnlyList<string> ViewOptions =
        [FreshnessPolicy.ChronologicalOrder, "RECENT_ACTIVITY", "TOP_POSTS", "CHRONOLOGICAL_LISTINGS"];

    private const string DateFilterFormat = "yyyy-MM-dd";

    /// <summary>The source input of a run.</summary>
    /// <exception cref="ScrapeValidationException">The criteria are invalid.</exception>
    public static Dictionary<string, object> Build(FacebookScrapeInput criteria, int maxJobs)
    {
        if (maxJobs <= 0) throw new ArgumentOutOfRangeException(nameof(maxJobs));

        var groupUrl = NormalizeGroupUrl(criteria.FacebookGroupUrl);
        var keyword = criteria.FacebookSearchKeyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            var group = new Uri(groupUrl).Segments[^1].TrimEnd('/');
            return new Dictionary<string, object>
            {
                ["endpoint"] = "group-search-posts",
                [group.All(char.IsAsciiDigit) ? "groupId" : "groupName"] = group,
                ["keyword"] = keyword,
                ["maxItems"] = Math.Min(maxJobs, ReadCap.Ceiling),
                ["splitItems"] = true
            };
        }

        var view = criteria.FacebookViewOption ?? FreshnessPolicy.ChronologicalOrder;
        if (!ViewOptions.Contains(view))
            throw new ScrapeValidationException("Thứ tự sắp xếp bài Facebook không hợp lệ.");
        var input = new Dictionary<string, object>
        {
            ["startUrls"] = new[] { new { url = groupUrl } },
            ["resultsLimit"] = Math.Min(maxJobs, ReadCap.Ceiling),
            ["viewOption"] = view
        };
        if (!string.IsNullOrWhiteSpace(criteria.FacebookOnlyPostsNewerThan))
        {
            if (!DateOnly.TryParseExact(criteria.FacebookOnlyPostsNewerThan, DateFilterFormat,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ScrapeValidationException($"Ngày lọc Facebook phải có dạng {DateFilterFormat}.");
            // The source only honours the date filter together with chronological order.
            if (view == FreshnessPolicy.ChronologicalOrder)
                input["onlyPostsNewerThan"] = date.ToString(DateFilterFormat, CultureInfo.InvariantCulture);
        }
        return input;
    }

    /// <summary>The canonical group URL of what the user typed: a group URL or a numeric group id.</summary>
    /// <exception cref="ScrapeValidationException">It is not a group URL or id.</exception>
    public static string NormalizeGroupUrl(string? value)
    {
        if (value is null) throw new ScrapeValidationException("Nhập URL nhóm Facebook.");
        var normalized = GroupReference.Normalize(value);
        if (normalized != null) return normalized;
        if (GroupReference.IsShareLink(value))
            throw new ScrapeValidationException("Đây là link chia sẻ ngắn của Facebook, hệ thống chưa đọc trực tiếp được. Hãy mở link đó trong trình duyệt, đợi trang nhóm hiện ra rồi sao chép địa chỉ trên thanh trình duyệt (dạng facebook.com/groups/...) và dán vào đây.");
        throw new ScrapeValidationException("Vui lòng nhập URL nhóm Facebook hợp lệ: https://www.facebook.com/groups/<id số>/ hoặc https://www.facebook.com/groups/<tên>/ (hoặc chỉ id số của nhóm).");
    }
}

/// <summary>The source read the group but reported an error record. <see cref="UserMessage"/> is shown to the run's owner.</summary>
public sealed class FacebookSearchException : InvalidOperationException
{
    public const string NoItems = "no_items";
    public const string SourceError = "source_error";

    public string UserMessage { get; }

    public FacebookSearchException(string runId, string code)
        : base($"Facebook group fetch failed: Run={runId}, Code={code}. Check the Apify run log.")
    {
        UserMessage = code == NoItems
            ? "Apify không đọc được bài đăng trong nhóm Facebook (no_items). Hãy kiểm tra URL nhóm và quyền truy cập công khai."
            : "Apify báo lỗi khi đọc bài đăng trong nhóm Facebook. Hãy kiểm tra log của lượt chạy trên Apify.";
    }
}
