using System.Net;
using System.Text.RegularExpressions;

namespace JobAggregator.BusinessLogic.Services;

/// <summary>Turns the HTML that job sites publish into plain text without losing its line structure.</summary>
public static partial class HtmlText
{
    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"<\s*br\s*/?\s*>|<\s*/\s*(p|div|li|ul|ol|h[1-6]|tr)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakPattern();

    [GeneratedRegex(@"<\s*li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItemPattern();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"[ \t\u00A0]+")]
    private static partial Regex SpacesPattern();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLinesPattern();

    /// <summary>
    /// Block tags (&lt;br&gt;, &lt;/p&gt;, &lt;/li&gt;, &lt;/div&gt;) become line breaks, list items get a "- " marker,
    /// remaining tags are dropped and entities are decoded.
    /// </summary>
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var text = CommentPattern().Replace(html, string.Empty);
        text = ListItemPattern().Replace(text, "\n- ");
        text = LineBreakPattern().Replace(text, "\n");
        text = TagPattern().Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text).Replace("\r", string.Empty);
        var lines = text.Split('\n').Select(line => SpacesPattern().Replace(line, " ").Trim());
        var joined = BlankLinesPattern().Replace(string.Join('\n', lines), "\n\n");
        return joined.Replace("\n\n- ", "\n- ").Trim();
    }
}