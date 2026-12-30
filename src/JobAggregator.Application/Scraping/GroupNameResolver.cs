using System.Net;
using System.Text.RegularExpressions;

namespace JobAggregator.Application.Scraping;

/// <summary>
/// Khi nào một nhóm Facebook cần đọc tên, và đọc tên đó từ thẻ title của trang nhóm. Việc tải trang nằm ở
/// <c>IGroupNameResolver</c> (Infrastructure).
/// </summary>
public static class GroupNameResolver
{
    private static readonly Regex TitleRegex = new("<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly string[] Generic = ["facebook", "log in or sign up", "đăng nhập hoặc đăng ký", "đăng nhập facebook", "log into facebook", "content isn't available", "nội dung không hiển thị"];


    public static bool NeedsName(string? name, string? externalId) =>
        string.IsNullOrWhiteSpace(name) || name.All(char.IsAsciiDigit) || (externalId != null && name == externalId);


    public static string? ParseTitle(string? html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        var match = TitleRegex.Match(html);
        if (!match.Success) return null;
        var title = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
        title = Regex.Replace(title, @"\s+", " ");
        if (title.EndsWith(" | Facebook", StringComparison.OrdinalIgnoreCase)) title = title[..^11].Trim();
        if (title.Length == 0 || title.Length > 200) return null;
        if (Generic.Any(g => title.Equals(g, StringComparison.OrdinalIgnoreCase))) return null;
        return title;
    }
}
