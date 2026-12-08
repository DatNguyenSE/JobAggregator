namespace JobAggregator.BusinessLogic.DTOs;

/// <summary>
/// Yêu cầu tìm kiếm việc làm Facebook đã lưu trong cơ sở dữ liệu
/// </summary>
public class FacebookSearchDto
{
    /// <summary>
    /// ID nhóm Facebook cần xem tin tuyển dụng
    /// </summary>
    public Guid FacebookGroupId { get; set; }

    /// <summary>
    /// Từ khóa tìm kiếm trong nội dung bài viết
    /// </summary>
    public string Keyword { get; set; } = string.Empty;

    /// <summary>
    /// Trang hiện tại (Mặc định 1)
    /// </summary>
    public int Page { get; set; } = 1;

    /// <summary>
    /// Số lượng bài viết mỗi trang (Mặc định 20)
    /// </summary>
    public int PageSize { get; set; } = 20;

    /// <summary>
    /// Chỉ lấy tin có nhãn nghề này (xem OccupationCatalog)
    /// </summary>
    public string? Occupation { get; set; }

    /// <summary>
    /// Mặc định ẩn tin đã hết hạn nộp hồ sơ; đặt true để xem cả tin hết hạn
    /// </summary>
    public bool IncludeExpired { get; set; }

    /// <summary>Lọc theo mức kinh nghiệm (bỏ trống = không lọc)</summary>
    public string[] ExperienceLevels { get; set; } = Array.Empty<string>();

    /// <summary>Lọc theo cấp bậc (bỏ trống = không lọc)</summary>
    public string[] SeniorityLevels { get; set; } = Array.Empty<string>();

    public SearchCriteriaDto ToSearchCriteria() => new()
    {
        Sources = new[] { "facebook" },
        FacebookGroupId = FacebookGroupId,
        Keyword = Keyword,
        Page = Page,
        PageSize = PageSize,
        Occupation = Occupation,
        ExperienceLevels = ExperienceLevels ?? Array.Empty<string>(),
        SeniorityLevels = SeniorityLevels ?? Array.Empty<string>(),
        IncludeExpired = IncludeExpired
    };
}
