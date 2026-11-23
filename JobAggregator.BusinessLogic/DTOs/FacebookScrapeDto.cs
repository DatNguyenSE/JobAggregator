namespace JobAggregator.BusinessLogic.DTOs;

/// <summary>
/// Yêu cầu kích hoạt phiên cào việc làm mới từ Nhóm Facebook
/// </summary>
public class FacebookScrapeDto
{
    /// <summary>Từ khóa tìm bài trong nhóm. Bỏ trống để quét bảng tin.</summary>
    public string? FacebookSearchKeyword { get; set; }

    /// <summary>
    /// ID nhóm Facebook đã lưu trong hệ thống (Tùy chọn nếu đã truyền FacebookGroupUrl)
    /// </summary>
    public Guid? FacebookGroupId { get; set; }

    /// <summary>
    /// Đường dẫn trực tiếp của nhóm Facebook (ví dụ: 'https://www.facebook.com/groups/tuyendungit/')
    /// </summary>
    public string? FacebookGroupUrl { get; set; }

    /// <summary>
    /// Chế độ hiển thị bài viết ('CHRONOLOGICAL', 'RECENT_ACTIVITY', 'TOP_POSTS')
    /// </summary>
    public string? FacebookViewOption { get; set; }

    /// <summary>
    /// Chỉ lấy các bài viết đăng sau thời điểm này (ISO format hoặc ngày)
    /// </summary>
    public string? FacebookOnlyPostsNewerThan { get; set; }

    /// <summary>
    /// Số lượng bài viết tối đa cần quét (Mặc định 5, tối đa theo gói)
    /// </summary>
    public int MaxJobs { get; set; } = 5;

    public SearchCriteriaDto ToSearchCriteria() => new()
    {
        Sources = new[] { "facebook" },
        FacebookSearchKeyword = FacebookSearchKeyword,
        FacebookGroupId = FacebookGroupId,
        FacebookGroupUrl = FacebookGroupUrl,
        FacebookViewOption = FacebookViewOption,
        FacebookOnlyPostsNewerThan = FacebookOnlyPostsNewerThan,
        MaxJobs = MaxJobs
    };
}
