using System.Globalization;
using System.Text;

namespace JobAggregator.BusinessLogic.Services.Scrapers;

/// <summary>
/// The occupation labels used across all sources. They are Vieclam24h's own "nghề nghiệp" list
/// (initCommon.data.occupation in its page data), so Vieclam24h ids map directly and Facebook posts
/// are classified by Bedrock into the same list. Unknown ids or labels are dropped, never invented.
/// </summary>
public static class OccupationCatalog
{
    /// <summary>Label used when nothing else fits. It is also Vieclam24h's own catch-all (id 35).</summary>
    public const string Fallback = "Nghề nghiệp khác";

    public const int MaxLabels = 3;

    private static readonly (int Id, string Name)[] Entries =
    [
        (1, "Hành chính - Thư ký"),
        (2, "An ninh - Bảo vệ"),
        (3, "Thiết kế - Sáng tạo nghệ thuật"),
        (4, "Kiến trúc - Thiết kế nội ngoại thất"),
        (5, "Khách sạn - Nhà hàng - Du lịch"),
        (6, "Bán sỉ - Bán lẻ - Quản lý cửa hàng"),
        (7, "IT Phần cứng - Mạng"),
        (8, "IT Phần mềm"),
        (9, "Sản xuất - Lắp ráp - Chế biến"),
        (10, "Vận hành - Bảo trì - Bảo dưỡng"),
        (11, "Nông - Lâm - Ngư nghiệp"),
        (12, "Marketing"),
        (13, "Bán hàng - Kinh doanh"),
        (14, "Thu mua - Kho Vận - Chuỗi cung ứng"),
        (15, "Xuất Nhập Khẩu"),
        (16, "Vận Tải - Lái xe - Giao nhận"),
        (17, "Kế toán"),
        (18, "Tài chính - Đầu tư - Chứng Khoán"),
        (19, "Ngân hàng"),
        (20, "Khai thác năng lượng - Khoáng sản - Địa chất"),
        (21, "Y tế - Chăm sóc sức khỏe"),
        (22, "Nhân sự"),
        (23, "Bảo hiểm"),
        (24, "Thông tin - Truyền thông - Quảng cáo"),
        (25, "Luật - Pháp Lý - Tuân thủ"),
        (26, "Kiểm toán"),
        (27, "Quản lý dự án"),
        (28, "Quản lý tiêu chuẩn và chất lượng"),
        (29, "Bất động sản"),
        (30, "Chăm sóc khách hàng"),
        (31, "Xây dựng"),
        (32, "Giáo dục - Đào tạo"),
        (33, "Phân tích - Thống kê dữ liệu"),
        (34, "Khoa học - Kỹ thuật"),
        (35, Fallback),
        (36, "An toàn lao động"),
        (37, "Biên phiên dịch"),
        (38, "Bưu chính viễn thông"),
        (39, "Dầu khí"),
        (40, "Dệt may - Da giày - Thời trang"),
        (41, "Điện - Điện tử - Điện lạnh"),
        (42, "Dược phẩm"),
        (43, "Hóa học - Hóa sinh"),
        (44, "Môi trường - Xử lý chất thải"),
        (45, "Thực phẩm - Đồ uống"),
        (46, "Chăn nuôi - Thú y"),
        (47, "Cơ khí - Ô tô - Tự động hóa"),
        (48, "Công nghệ thực phẩm - Dinh dưỡng"),
        (49, "Lao động phổ thông"),
        (50, "Phi chính phủ - Phi lợi nhuận"),
        (51, "Truyền hình - Báo chí - Biên tập"),
        (52, "Xuất bản - In ấn"),
        (53, "Thực tập sinh"),
    ];

    private static readonly Dictionary<int, string> ById = Entries.ToDictionary(e => e.Id, e => e.Name);
    private static readonly Dictionary<string, string> ByKey = Entries.ToDictionary(e => Key(e.Name), e => e.Name);

    public static IReadOnlyList<string> Names { get; } = Entries.Select(e => e.Name).ToArray();

    /// <summary>Label for a Vieclam24h occupation id, or null when the id is not in the catalog.</summary>
    public static string? TryName(int id) => ById.GetValueOrDefault(id);

    /// <summary>Returns the exact catalog label for a loosely written one, or null if it is not a catalog label.</summary>
    public static string? Canonicalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : ByKey.GetValueOrDefault(Key(value));

    /// <summary>
    /// Canonical, distinct labels in the given order (at most <see cref="MaxLabels"/>). Anything that is not
    /// a catalog label is dropped. When nothing valid remains the result is <see cref="Fallback"/>.
    /// </summary>
    public static string[] Normalize(IEnumerable<string?>? values)
    {
        var labels = (values ?? [])
            .Select(Canonicalize)
            .OfType<string>()
            .Distinct()
            .Take(MaxLabels)
            .ToArray();
        return labels.Length > 0 ? labels : [Fallback];
    }

    /// <summary>The catalog as a bullet list for the Bedrock prompt.</summary>
    public static string PromptList() => string.Join("\n", Names.Select(name => "- " + name));

    // Case, accent and punctuation-insensitive comparison key, e.g. "Thực phẩm - Đồ uống" -> "thuc pham do uong".
    private static string Key(string value)
    {
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var ch in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var c = ch is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(ch);
            if (char.IsLetterOrDigit(c))
            {
                if (pendingSpace && builder.Length > 0) builder.Append(' ');
                builder.Append(c);
                pendingSpace = false;
            }
            else
            {
                pendingSpace = true;
            }
        }
        return builder.ToString();
    }
}
