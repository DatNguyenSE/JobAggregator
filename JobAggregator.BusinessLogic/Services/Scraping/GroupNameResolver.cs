using System.Net;
using JobAggregator.BusinessLogic.Networking;
using System.Text.RegularExpressions;

namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>Đọc tên nhóm Facebook công khai từ thẻ title của trang nhóm. Lỗi thì trả null, không bao giờ ném.</summary>
public static class GroupNameResolver
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly Regex TitleRegex = new("<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly string[] Generic = ["facebook", "log in or sign up", "đăng nhập hoặc đăng ký", "đăng nhập facebook", "log into facebook", "content isn't available", "nội dung không hiển thị"];

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(Ipv6Egress.CreateHandler(allowAutoRedirect: true)) { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("facebookexternalhit/1.1");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi-VN,vi;q=0.9");
        return client;
    }

    public static bool NeedsName(string? name, string? externalId) =>
        string.IsNullOrWhiteSpace(name) || name.All(char.IsAsciiDigit) || (externalId != null && name == externalId);

    public static async Task<string?> ResolveAsync(string canonicalUrl, CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.GetAsync(canonicalUrl, HttpCompletionOption.ResponseContentRead, ct);
            if (!response.IsSuccessStatusCode) return null;
            var html = await response.Content.ReadAsStringAsync(ct);
            return ParseTitle(html);
        }
        catch
        {
            return null;
        }
    }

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
