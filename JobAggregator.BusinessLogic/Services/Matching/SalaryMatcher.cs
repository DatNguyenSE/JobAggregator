using System.Globalization;
using System.Text.RegularExpressions;

namespace JobAggregator.BusinessLogic.Services.Matching;

/// <summary>A salary read from free text. A null bound means open ("từ 8 triệu" has no maximum). Period is month, hour or null.</summary>
public sealed record SalaryRange(long? Min, long? Max, string? Period);

/// <summary>
/// "Mức lương mong muốn". Job salaries are free text ("8000000 - 12000000 VNĐ", "27k/h", "10-15 triệu/tháng"), so
/// they are read here. A job is dropped only when its salary is clear, is quoted per the same period as the wish
/// (month or hour), and the two ranges do not overlap. Anything unclear is kept.
/// </summary>
public static class SalaryMatcher
{
    public const string Month = "month";
    public const string Hour = "hour";

    private static readonly RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private static readonly Regex Amount = new(
        @"(?<![\d.,])(?<n>\d{1,3}(?:[.,]\d{3})+|\d+(?:[.,]\d+)?)(?:\s*\+?\s*(?<u>nghìn|ngàn|triệu|tr\b|k\b|m\b|vnđ|vnd|đồng|đ\b))?",
        Options);

    private static readonly Regex RangeSeparator = new(@"^\s*(?:-|–|—|đến|tới|~)\s*$", Options);
    private static readonly Regex OpenMaxPrefix = new(@"(?:từ|trên|hơn|>=|≥|>)\s*$", Options);
    private static readonly Regex OpenMinPrefix = new(@"(?:tối\s*đa|up\s*to|lên\s*tới|đến|tới|<=|≤)\s*$", Options);
    private static readonly Regex HourWord = new(@"/\s*(?:giờ|h\b|hr\b|hour)|\bmỗi\s*giờ|\bgiờ\b", Options);
    private static readonly Regex MonthWord = new(@"/\s*(?:tháng|th\b|month)|\btháng\b", Options);
    private static readonly Regex OtherWord = new(@"/\s*(?:ngày|day|ca\b|tua\b|tu\b|buổi|lượt|sản phẩm|đơn)", Options);

    public static bool IsWanted(long? min, long? max) => (min ?? 0) > 0 || (max ?? 0) > 0;

    /// <summary>The first salary in the text, or null when there is none or it cannot be read.</summary>
    public static SalaryRange? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lower = text.ToLowerInvariant().Replace('\u00a0', ' ');
        var tokens = Amount.Matches(lower).Select(Token.From).ToList();
        for (var i = 0; i < tokens.Count; i++)
        {
            var a = tokens[i];
            var b = i + 1 < tokens.Count ? tokens[i + 1] : null;
            if (b != null && RangeSeparator.IsMatch(lower[a.End..b.Start]) && (b.HasUnit || a.HasUnit || b.Value >= 1000))
            {
                // "10-15 triệu" and "100-200k": the unit of the second number also belongs to the first.
                var unit = a.Factor >= 1000 ? a.Factor : a.Value < 1000 && b.Factor >= 1000 ? b.Factor : 1;
                var low = (long)(a.Value * unit);
                var high = (long)(b.Value * (b.Factor >= 1000 ? b.Factor : 1));
                if (low <= 0 || high <= 0) continue;
                return Build(lower, a.Start, b.End, Math.Min(low, high), Math.Max(low, high), openMax: false, openMin: false);
            }
            var single = a.Value * (a.Factor >= 1000 ? a.Factor : 1);
            if (single < 1000) continue;
            var before = lower[..a.Start];
            var value = (long)single;
            return OpenMaxPrefix.IsMatch(before) ? Build(lower, a.Start, a.End, value, value, openMax: true, openMin: false)
                : OpenMinPrefix.IsMatch(before) ? Build(lower, a.Start, a.End, value, value, openMax: false, openMin: true)
                : Build(lower, a.Start, a.End, value, value, openMax: false, openMin: false);
        }
        return null;
    }

    /// <summary>
    /// True when the job's salary can be ruled out against the wish, false only then. Needs a readable job salary,
    /// the same period on both sides, and ranges that do not overlap.
    /// </summary>
    public static bool Matches(string? jobSalaryText, long? wantedMin, long? wantedMax, string? wantedPeriod)
    {
        if (!IsWanted(wantedMin, wantedMax)) return true;
        var job = Parse(jobSalaryText);
        if (job is null || job.Period is null || wantedPeriod is null || job.Period != wantedPeriod) return true;
        var jobLow = job.Min ?? 0;
        var jobHigh = job.Max ?? long.MaxValue;
        if (wantedMax is > 0 && jobLow > wantedMax) return false;
        if (wantedMin is > 0 && jobHigh < wantedMin) return false;
        return true;
    }

    private static SalaryRange Build(string text, int start, int end, long min, long max, bool openMax, bool openMin)
    {
        // The period is whatever follows on the same line: "…/giờ", "…/tháng", "…/tua". Without a marker, a
        // salary that reaches a million is read as monthly.
        var lineEnd = text.IndexOf('\n', end);
        var tail = text[start..(lineEnd < 0 ? text.Length : lineEnd)];
        string? period = null;
        if (OtherWord.IsMatch(tail)) period = null;
        else if (HourWord.IsMatch(tail)) period = Hour;
        else if (MonthWord.IsMatch(tail)) period = Month;
        else if (max >= 1_000_000) period = Month;
        return new SalaryRange(openMin ? null : min, openMax ? null : max, period);
    }

    private sealed record Token(int Start, int End, double Value, long Factor, bool HasUnit)
    {
        public static Token From(Match match)
        {
            var unit = match.Groups["u"].Value;
            var factor = unit switch
            {
                "nghìn" or "ngàn" or "k" => 1_000L,
                "triệu" or "tr" or "m" => 1_000_000L,
                _ => 1L,
            };
            return new Token(match.Index, match.Index + match.Length, ParseNumber(match.Groups["n"].Value), factor, unit.Length > 0);
        }

        // "30.000" and "3,000,000" are thousand groups; "1,5" and "2.5" are decimals.
        private static double ParseNumber(string text)
        {
            var grouped = Regex.IsMatch(text, @"^\d{1,3}(?:[.,]\d{3})+$");
            var clean = grouped ? text.Replace(".", "").Replace(",", "") : text.Replace(',', '.');
            return double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
        }
    }
}
