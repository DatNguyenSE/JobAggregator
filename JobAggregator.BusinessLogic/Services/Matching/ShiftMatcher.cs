using System.Text.RegularExpressions;

namespace JobAggregator.BusinessLogic.Services.Matching;

/// <summary>
/// "Ca làm mong muốn". Job hours and days are free text ("6h30-12h", "Thứ 2 – Thứ 7 | 7h30 - 17h30"), so they are
/// read here instead of stored. A job is dropped only when it clearly states hours or days and none of them fits
/// a shift the user picked. A job that says nothing, or says it rotates shifts, is kept.
/// </summary>
public static class ShiftMatcher
{
    public const string Morning = "morning";
    public const string Afternoon = "afternoon";
    public const string Evening = "evening";
    public const string Weekend = "weekend";
    public const string Flexible = "flexible";

    public static readonly IReadOnlyList<string> All = [Morning, Afternoon, Evening, Weekend, Flexible];

    /// <summary>What a job's hours and days text says. <c>Weekend</c> is null when it does not say.</summary>
    public sealed record JobShifts(IReadOnlySet<string> TimesOfDay, bool? Weekend, bool Flexible);

    private static readonly RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.Compiled;

    // 6h30-12h, 7g đến 17g, 10:00 – 18:00, 8-17h. At least one side must carry an h, g, giờ or :mm marker so that
    // "Thứ 2 - 7" or a date is not read as a time.
    private static readonly Regex TimeRange = new(
        @"(?<![\d:.])(?<h1>\d{1,2})(?:\s*(?<k1>[hg]|giờ)\s*(?<m1>\d{2})?|:(?<c1>\d{2}))?\s*(?:-|–|—|đến|tới|~)\s*(?<h2>\d{1,2})(?:\s*(?<k2>[hg]|giờ)\s*(?<m2>\d{2})?|:(?<c2>\d{2}))?(?!\d)",
        Options);

    private static readonly Regex MorningWord = new(@"\bsáng\b(?!\s*tạo)", Options);
    private static readonly Regex AfternoonWord = new(@"\bchiều\b", Options);
    private static readonly Regex EveningWord = new(@"\b(?:tối(?!\s*(?:thiểu|đa|ưu))|đêm)\b", Options);
    private static readonly Regex FlexibleWord = new(@"linh\s*hoạt|xoay\s*ca|ca\s*kíp|theo\s*ca|tự\s*do|sắp\s*xếp\s*ca|thoải\s*mái", Options);

    private static readonly Regex NegatedWeekend = new(
        @"(?:nghỉ|không\s+làm|trừ)\s*(?:vào\s*)?(?:thứ\s*(?:7|bảy)|t7|chủ\s*nhật|cn|cuối\s*tuần)", Options);

    private static readonly Regex WeekendWord = new(
        @"cuối\s*tuần|thứ\s*(?:7|bảy)|\bt7\b|chủ\s*nhật|\bcn\b|\b7\s*ngày|cả\s*tuần|h[àằ]ng\s*ngày|mỗi\s*ngày", Options);

    private static readonly Regex DayRange = new(
        @"(?:thứ|\bt)\s*(?<from>[2-7])\s*(?:-|–|—|đến|tới)\s*(?:(?:thứ|t)\s*)?(?<to>[2-7]|cn|chủ\s*nhật)", Options);

    /// <summary>The supported shift codes in the input, lower-cased, distinct. Unknown values are dropped.</summary>
    public static string[] Normalize(IEnumerable<string?>? values) =>
        (values ?? [])
            .Select(v => (v ?? "").Trim().ToLowerInvariant())
            .Where(v => All.Contains(v))
            .Distinct()
            .ToArray();

    public static JobShifts Parse(string? workingHours, string? workingDays)
    {
        var text = ((workingHours ?? "") + "\n" + (workingDays ?? "")).ToLowerInvariant();
        var times = new HashSet<string>();
        foreach (Match match in TimeRange.Matches(text)) AddRange(times, match);
        if (MorningWord.IsMatch(text)) times.Add(Morning);
        if (AfternoonWord.IsMatch(text)) times.Add(Afternoon);
        if (EveningWord.IsMatch(text)) times.Add(Evening);
        return new JobShifts(times, ParseWeekend(text), FlexibleWord.IsMatch(text));
    }

    /// <summary>
    /// True when the job fits at least one wanted shift, or when its text does not say enough to rule every one out.
    /// An empty wanted list means no filter.
    /// </summary>
    public static bool Matches(string? workingHours, string? workingDays, IReadOnlyCollection<string> wanted)
    {
        var shifts = Normalize(wanted);
        if (shifts.Length == 0 || shifts.Contains(Flexible)) return true;
        var job = Parse(workingHours, workingDays);
        if (job.Flexible) return true;
        foreach (var shift in shifts)
        {
            if (shift == Weekend)
            {
                if (job.Weekend is null or true) return true;
            }
            else if (job.TimesOfDay.Count == 0 || job.TimesOfDay.Contains(shift))
            {
                return true;
            }
        }
        return false;
    }

    // Windows in hours from midnight. A range that ends before it starts runs past midnight, so two days are covered.
    private static readonly (string Shift, double Start, double End)[] Windows =
    [
        (Morning, 5, 12), (Afternoon, 12, 18), (Evening, 18, 29),
        (Morning, 29, 36), (Afternoon, 36, 42), (Evening, 42, 53),
    ];

    private static void AddRange(HashSet<string> times, Match match)
    {
        var hasMarker = match.Groups["k1"].Success || match.Groups["c1"].Success
            || match.Groups["k2"].Success || match.Groups["c2"].Success;
        if (!hasMarker) return;
        if (!TryTime(match, "h1", "m1", "c1", out var start) || !TryTime(match, "h2", "m2", "c2", out var end)) return;
        if (end <= start) end += 24;
        foreach (var (shift, from, to) in Windows)
        {
            // At least an hour inside the window, so "7h30-12h30" is a morning job, not also an afternoon one.
            if (Math.Min(end, to) - Math.Max(start, from) >= 1.0) times.Add(shift);
        }
    }

    private static bool TryTime(Match match, string hour, string minutes, string colonMinutes, out double value)
    {
        value = 0;
        if (!int.TryParse(match.Groups[hour].Value, out var h) || h > 24) return false;
        var minuteText = match.Groups[minutes].Success ? match.Groups[minutes].Value : match.Groups[colonMinutes].Value;
        var m = minuteText.Length > 0 && int.TryParse(minuteText, out var parsed) && parsed < 60 ? parsed : 0;
        value = h + m / 60.0;
        return true;
    }

    private static bool? ParseWeekend(string text)
    {
        var cleaned = NegatedWeekend.Replace(text, " ");
        var negated = cleaned != text;
        if (WeekendWord.IsMatch(cleaned)) return true;
        var ranges = DayRange.Matches(cleaned);
        foreach (Match range in ranges)
        {
            var end = Regex.Replace(range.Groups["to"].Value, @"\s+", " ");
            if (end is "7" or "cn" || end.StartsWith("chủ", StringComparison.Ordinal)) return true;
        }
        return negated || ranges.Count > 0 ? false : null;
    }
}
