using JobAggregator.Application.Catalog.Matching;
namespace JobAggregator.Application.Scraping;

/// <summary>Dữ kiện của một mục trong danh sách tìm kiếm Vieclam24h, đủ để quyết định có tải trang chi tiết hay không.</summary>
public sealed record Vieclam24hItemFacts(
    string ExternalId,
    DateTime? ExpiresAtUtc,
    string? ExperienceLevel,
    string? SeniorityLevel);

public enum Vieclam24hDecision
{
    Take,
    SkipExpired,
    SkipExperience,
    Stop,
    /// <summary>ExternalId đã được xét trước đó. Không tính vào bất kỳ bộ đếm nào.</summary>
    SkipDuplicate
}

/// <summary>
/// Bộ chọn tin Vieclam24h có trạng thái, thuần và không I/O. Bên gọi gọi <see cref="BeginPage"/>
/// cho mỗi trang rồi <see cref="Offer"/> cho từng mục theo thứ tự đọc. Chỉ tải trang chi tiết khi nhận <c>Take</c>.
/// </summary>
public sealed class Vieclam24hSelector
{
    public const int DefaultMaxPages = 5;
    public const string HintTargetReached = StopReasons.TargetReached;
    public const string HintReadCapReached = StopReasons.ReadCapReached;
    public const string HintSourceExhausted = StopReasons.SourceExhausted;

    private readonly int _target;
    private readonly DateTime _nowUtc;
    private readonly IReadOnlyCollection<string> _experienceFilter;
    private readonly IReadOnlyCollection<string> _seniorityFilter;
    private readonly int _maxPages;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    public Vieclam24hSelector(
        int target,
        DateTime now,
        IReadOnlyCollection<string>? experienceFilter = null,
        IReadOnlyCollection<string>? seniorityFilter = null,
        int maxPages = DefaultMaxPages)
    {
        _target = target;
        _nowUtc = now;
        _experienceFilter = experienceFilter ?? Array.Empty<string>();
        _seniorityFilter = seniorityFilter ?? Array.Empty<string>();
        _maxPages = maxPages;
    }

    public int Taken { get; private set; }
    public int ItemsRead { get; private set; }
    public int SkippedExpired { get; private set; }
    public int SkippedExperience { get; private set; }
    public int PagesRead { get; private set; }

    public int SkippedOutOfCriteria { get; private set; }
    public bool TargetReached => Taken >= _target;

    /// <summary>
    /// Mục đã nhận (<c>Take</c>) nhưng sau khi tải chi tiết lại không khớp từ khóa, địa điểm hoặc loại việc.
    /// Trả lại chỗ để vòng đọc tiếp tục tìm cho đủ số lượng.
    /// </summary>
    public void Release()
    {
        if (Taken > 0) Taken--;
        SkippedOutOfCriteria++;
    }

    /// <summary>Gọi khi bắt đầu đọc một trang. Trả false khi bên gọi phải dừng đọc trang.</summary>
    public bool BeginPage()
    {
        if (TargetReached || PagesRead >= _maxPages)
            return false;
        PagesRead++;
        return true;
    }

    public Vieclam24hDecision Offer(Vieclam24hItemFacts item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_seen.Contains(item.ExternalId))
            return Vieclam24hDecision.SkipDuplicate;

        if (TargetReached)
            return Vieclam24hDecision.Stop;
        ItemsRead++;

        _seen.Add(item.ExternalId);

        if (item.ExpiresAtUtc is { } expires && expires < _nowUtc)
        {
            SkippedExpired++;
            return Vieclam24hDecision.SkipExpired;
        }

        if (!ExperienceLevels.Matches(item.ExperienceLevel, _experienceFilter)
            || !SeniorityLevels.Matches(item.SeniorityLevel, _seniorityFilter))
        {
            SkippedExperience++;
            return Vieclam24hDecision.SkipExperience;
        }

        Taken++;
        return Vieclam24hDecision.Take;
    }

    /// <summary>Bên gọi báo nguồn đã hết trang. Hint vẫn do <see cref="StopHint"/> suy ra.</summary>
    public void MarkSourceExhausted() => SourceExhausted = true;

    public bool SourceExhausted { get; private set; }

    public string StopHint =>
        TargetReached ? HintTargetReached
        : PagesRead >= _maxPages && !SourceExhausted ? HintReadCapReached
        : HintSourceExhausted;
}
