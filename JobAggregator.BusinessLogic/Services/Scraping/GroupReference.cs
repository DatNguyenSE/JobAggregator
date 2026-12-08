using System.Text.RegularExpressions;

namespace JobAggregator.BusinessLogic.Services.Scraping;

public static class GroupReference
{
    private static readonly Regex DigitsOnly = new(@"^[0-9]+$", RegexOptions.CultureInvariant);
    private static readonly Regex GroupPath = new(@"^/groups/([A-Za-z0-9._-]+)/?$", RegexOptions.CultureInvariant);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);

    private static readonly string[] HostPrefixes =
    {
        "facebook.com", "www.facebook.com", "m.facebook.com", "web.facebook.com", "mbasic.facebook.com", "fb.com"
    };

    private static readonly string[] AllowedHosts =
    {
        "facebook.com", "www.facebook.com", "m.facebook.com", "web.facebook.com", "mbasic.facebook.com"
    };

    private static readonly char[] TrailingPunctuation = { '.', ',', ';', ':', '!', '?', ')', '"', '\'' };

    // "https://www.facebook.com/groups/<token>/" (token là id số hoặc tên, [A-Za-z0-9._-]+), hoặc null nếu đầu vào sai.
    public static string? Normalize(string? input)
    {
        var token = ExtractToken(input);
        if (token is null) return null;
        if (DigitsOnly.IsMatch(token)) return Build(token);

        var uri = ToFacebookUri(token);
        if (uri is null) return null;

        var match = GroupPath.Match(uri.AbsolutePath);
        return match.Success ? Build(match.Groups[1].Value) : null;
    }

    // Đúng khi input (sau bước trích link) là link chia sẻ Facebook hợp lệ: https, host Facebook, đường dẫn /share/...
    public static bool IsShareLink(string? input)
    {
        var token = ExtractToken(input);
        if (token is null) return false;
        var uri = ToFacebookUri(token);
        return uri is not null && uri.AbsolutePath.StartsWith("/share/", StringComparison.Ordinal);
    }

    private static string? ExtractToken(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var value = input.Trim();
        string? token = null;

        if (Whitespace.IsMatch(value))
        {
            foreach (var part in Whitespace.Split(value))
            {
                if (LooksLikeLink(part)) { token = part; break; }
            }
            if (token is null)
            {
                return DigitsOnly.IsMatch(value) ? value : null;
            }
        }
        else
        {
            token = value;
        }

        token = token.TrimEnd(TrailingPunctuation);
        return token.Length == 0 ? null : token;
    }

    private static bool LooksLikeLink(string part)
    {
        if (part.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            part.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var host in HostPrefixes)
        {
            if (part.StartsWith(host, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static Uri? ToFacebookUri(string token)
    {
        var candidate = token;
        if (!candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            var hasHostPrefix = false;
            foreach (var host in HostPrefixes)
            {
                if (candidate.StartsWith(host, StringComparison.OrdinalIgnoreCase)) { hasHostPrefix = true; break; }
            }
            if (!hasHostPrefix) return null;
            candidate = "https://" + candidate;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length > 0 ||
            Array.IndexOf(AllowedHosts, uri.Host) < 0)
            return null;
        return uri;
    }

    private static string Build(string token) => "https://www.facebook.com/groups/" + token + "/";
}
