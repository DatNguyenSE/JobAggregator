using JobAggregator.Domain.Entities;
using JobAggregator.Application.Catalog.Matching;

namespace JobAggregator.Application.DTOs;

/// <summary>
/// Yêu cầu tìm kiếm việc làm Vieclam24h đã lưu trong cơ sở dữ liệu
/// </summary>
public class Vieclam24hSearchDto
{
    /// <summary>
    /// Từ khóa tìm kiếm chức danh hoặc công ty
    /// </summary>
    public string Keyword { get; set; } = string.Empty;

    /// <summary>
    /// Địa điểm làm việc (Tỉnh / Thành phố)
    /// </summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// Loại công việc (Toàn thời gian, Part-time, v.v.)
    /// </summary>
    public string JobType { get; set; } = string.Empty;

    /// <summary>
    /// Trang hiện tại (Mặc định 1)
    /// </summary>
    public int Page { get; set; } = 1;

    /// <summary>
    /// Số lượng tin mỗi trang (Mặc định 20)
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

    /// <summary>Lọc theo hồ sơ: một trong các nhãn nghề (bỏ trống = không lọc)</summary>
    public string[] Occupations { get; set; } = Array.Empty<string>();
    /// <summary>Lọc theo hồ sơ: bất kỳ kỹ năng nào xuất hiện trong tin (bỏ trống = không lọc)</summary>
    public string[] Skills { get; set; } = Array.Empty<string>();
    /// <summary>Lọc theo hồ sơ: ca làm mong muốn (morning, afternoon, evening, weekend, flexible)</summary>
    public string[] Shifts { get; set; } = Array.Empty<string>();
    /// <summary>Lọc theo hồ sơ: khoảng lương mong muốn tính bằng VNĐ</summary>
    public long? SalaryMinVnd { get; set; }
    public long? SalaryMaxVnd { get; set; }
    /// <summary>month hoặc hour</summary>
    public string? SalaryPeriod { get; set; }
    /// <summary>Lọc theo trạng thái của chính người dùng: none, applied, rejected (bỏ trống = không lọc)</summary>
    public string[] UserStatuses { get; set; } = Array.Empty<string>();
    public SearchCriteriaDto ToSearchCriteria() => new()
    {
        Sources = [Platforms.Vieclam24h],
        UserStatuses = UserStatuses ?? Array.Empty<string>(),
        Keyword = Keyword,
        Location = Location,
        JobType = JobType,
        Page = Page,
        PageSize = PageSize,
        Occupation = Occupation,
        ExperienceLevels = ExperienceLevels ?? Array.Empty<string>(),
        SeniorityLevels = SeniorityLevels ?? Array.Empty<string>(),
        Occupations = Occupations ?? Array.Empty<string>(),
        Skills = Skills ?? Array.Empty<string>(),
        Shifts = Shifts ?? Array.Empty<string>(),
        SalaryMinVnd = SalaryMinVnd,
        SalaryMaxVnd = SalaryMaxVnd,
        SalaryPeriod = SalaryPeriod,
        IncludeExpired = IncludeExpired
    };
}
