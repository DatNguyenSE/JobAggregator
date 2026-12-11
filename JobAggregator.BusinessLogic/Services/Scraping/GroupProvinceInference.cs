using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using JobAggregator.DataAccess.Locations;

namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>Đoán tỉnh/thành của một nhóm Facebook từ tên nhóm. Không đoán được thì trả null.</summary>
public static class GroupProvinceInference
{
    // Unaccented aliases per province come from LocationCatalog (locations.json, "groupNameAliases").
    private static readonly (string Province, Regex Pattern)[] Compiled = LocationCatalog.Provinces
        .Where(p => p.GroupNameAliases.Length > 0)
        .Select(p => (p.Name, new Regex(@"(?<![a-z0-9])(" + string.Join("|", p.GroupNameAliases.OrderByDescending(a => a.Length).Select(Regex.Escape)) + @")(?![a-z0-9])", RegexOptions.Compiled)))
        .ToArray();

    public static string? Infer(string? groupName)
    {
        var text = Normalize(groupName);
        if (text.Length == 0) return null;
        // The earliest match wins. At the same position the longer alias wins, so "vinh long" is Vĩnh Long, not "vinh" (Nghệ An).
        string? best = null;
        var bestIndex = int.MaxValue;
        var bestLength = 0;
        foreach (var (province, pattern) in Compiled)
        {
            var m = pattern.Match(text);
            if (m.Success && (m.Index < bestIndex || (m.Index == bestIndex && m.Length > bestLength)))
            { best = province; bestIndex = m.Index; bestLength = m.Length; }
        }
        return best;
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var decomposed = value.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return Regex.Replace(sb.ToString().Normalize(NormalizationForm.FormC), @"[^a-z0-9.]+", " ").Trim();
    }
}
