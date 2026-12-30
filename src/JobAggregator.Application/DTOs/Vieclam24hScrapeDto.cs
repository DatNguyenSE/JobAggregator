using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.DTOs;

/// <summary>
/// Yêu cầu kích hoạt phiên cào việc làm mới từ Vieclam24h
/// </summary>
public class Vieclam24hScrapeDto
{
    /// <summary>
    /// Từ khóa việc làm cần cào (ví dụ: 'Lập trình viên .NET', 'Kế toán')
    /// </summary>
    public string Keyword { get; set; } = string.Empty;

    /// <summary>
    /// Tỉnh / Thành phố (ví dụ: 'Hồ Chí Minh', 'Hà Nội')
    /// </summary>
    public string Province { get; set; } = string.Empty;

    /// <summary>
    /// Quận / Huyện (ví dụ: 'Quận 1', 'Cầu Giấy')
    /// </summary>
    public string District { get; set; } = string.Empty;

    /// <summary>
    /// Hình thức làm việc (ví dụ: 'Toàn thời gian', 'Bán thời gian')
    /// </summary>
    public string JobType { get; set; } = string.Empty;

    /// <summary>
    /// Số lượng tin tối đa cần cào trong phiên (Mặc định 10, tối đa theo gói)
    /// </summary>
    public int MaxJobs { get; set; } = 10;

    /// <summary>Lọc theo mức kinh nghiệm (bỏ trống = không lọc)</summary>
    public string[] ExperienceLevels { get; set; } = Array.Empty<string>();

    /// <summary>Lọc theo cấp bậc (bỏ trống = không lọc)</summary>
    public string[] SeniorityLevels { get; set; } = Array.Empty<string>();

    public SearchCriteriaDto ToSearchCriteria() => new()
    {
        Sources = [Platforms.Vieclam24h],
        Keyword = Keyword,
        Province = Province,
        District = District,
        JobType = JobType,
        ExperienceLevels = ExperienceLevels ?? Array.Empty<string>(),
        SeniorityLevels = SeniorityLevels ?? Array.Empty<string>(),
        MaxJobs = MaxJobs
    };
}
