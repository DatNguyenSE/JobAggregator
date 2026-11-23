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

    public SearchCriteriaDto ToSearchCriteria() => new()
    {
        Sources = new[] { "facebook" },
        FacebookGroupId = FacebookGroupId,
        Keyword = Keyword,
        Page = Page,
        PageSize = PageSize
    };
}
