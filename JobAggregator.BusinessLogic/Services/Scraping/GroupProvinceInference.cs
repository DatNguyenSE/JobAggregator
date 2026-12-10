using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>Đoán tỉnh/thành của một nhóm Facebook từ tên nhóm. Không đoán được thì trả null.</summary>
public static class GroupProvinceInference
{
    private static readonly (string Province, string[] Aliases)[] Table =
    [
        ("TP.HCM", ["tphcm", "tp hcm", "tp.hcm", "hcm", "ho chi minh", "sai gon", "saigon", "sg", "thu duc", "go vap", "binh thanh", "tan binh", "tan phu", "phu nhuan", "binh tan", "hoc mon", "cu chi", "nha be", "binh chanh", "vinhomes grand park"]),
        ("Hà Nội", ["ha noi", "hanoi", "hn", "cau giay", "dong da", "ba dinh", "hai ba trung", "hoan kiem", "thanh xuan", "nam tu liem", "bac tu liem", "ha dong", "long bien", "hoang mai", "tay ho"]),
        ("Đà Nẵng", ["da nang", "danang", "dn"]),
        ("Hải Phòng", ["hai phong", "haiphong"]),
        ("Cần Thơ", ["can tho", "cantho"]),
        ("Bình Dương", ["binh duong", "di an", "thuan an", "thu dau mot", "ben cat", "tan uyen"]),
        ("Đồng Nai", ["dong nai", "bien hoa", "long thanh", "nhon trach"]),
        ("Bà Rịa - Vũng Tàu", ["ba ria", "vung tau", "brvt"]),
        ("Thừa Thiên Huế", ["thua thien hue", "hue"]),
        ("Khánh Hòa", ["khanh hoa", "nha trang", "cam ranh"]),
        ("Lâm Đồng", ["lam dong", "da lat", "dalat", "bao loc"]),
        ("Đắk Lắk", ["dak lak", "daklak", "buon ma thuot"]),
        ("Quảng Ninh", ["quang ninh", "ha long", "mong cai"]),
        ("Nghệ An", ["nghe an", "vinh"]),
        ("Thanh Hóa", ["thanh hoa"]),
        ("Long An", ["long an"]),
        ("Tiền Giang", ["tien giang", "my tho"]),
        ("Tây Ninh", ["tay ninh"]),
        ("An Giang", ["an giang", "long xuyen", "chau doc"]),
        ("Kiên Giang", ["kien giang", "rach gia", "phu quoc"]),
        ("Bắc Ninh", ["bac ninh"]),
        ("Bắc Giang", ["bac giang"]),
        ("Hải Dương", ["hai duong"]),
        ("Hưng Yên", ["hung yen"]),
        ("Thái Nguyên", ["thai nguyen"]),
        ("Vĩnh Phúc", ["vinh phuc", "vinh yen"]),
        ("Phú Thọ", ["phu tho", "viet tri"]),
        ("Nam Định", ["nam dinh"]),
        ("Thái Bình", ["thai binh"]),
        ("Ninh Bình", ["ninh binh"]),
        ("Hà Nam", ["ha nam"]),
        ("Hà Tĩnh", ["ha tinh"]),
        ("Quảng Bình", ["quang binh", "dong hoi"]),
        ("Quảng Trị", ["quang tri"]),
        ("Quảng Nam", ["quang nam", "hoi an", "tam ky"]),
        ("Quảng Ngãi", ["quang ngai"]),
        ("Bình Định", ["binh dinh", "quy nhon"]),
        ("Phú Yên", ["phu yen", "tuy hoa"]),
        ("Ninh Thuận", ["ninh thuan", "phan rang"]),
        ("Bình Thuận", ["binh thuan", "phan thiet", "mui ne"]),
        ("Bình Phước", ["binh phuoc", "dong xoai"]),
        ("Gia Lai", ["gia lai", "pleiku"]),
        ("Kon Tum", ["kon tum", "kontum"]),
        ("Đắk Nông", ["dak nong", "daknong"]),
        ("Đồng Tháp", ["dong thap", "cao lanh", "sa dec"]),
        ("Vĩnh Long", ["vinh long"]),
        ("Trà Vinh", ["tra vinh"]),
        ("Bến Tre", ["ben tre"]),
        ("Sóc Trăng", ["soc trang"]),
        ("Hậu Giang", ["hau giang"]),
        ("Bạc Liêu", ["bac lieu"]),
        ("Cà Mau", ["ca mau"]),
        ("Lạng Sơn", ["lang son"]),
        ("Lào Cai", ["lao cai", "sapa", "sa pa"]),
        ("Yên Bái", ["yen bai"]),
        ("Tuyên Quang", ["tuyen quang"]),
        ("Hà Giang", ["ha giang"]),
        ("Cao Bằng", ["cao bang"]),
        ("Bắc Kạn", ["bac kan"]),
        ("Sơn La", ["son la"]),
        ("Điện Biên", ["dien bien"]),
        ("Lai Châu", ["lai chau"]),
        ("Hòa Bình", ["hoa binh"]),
    ];

    private static readonly (string Province, Regex Pattern)[] Compiled = Table
        .Select(t => (t.Province, new Regex(@"(?<![a-z0-9])(" + string.Join("|", t.Aliases.Select(Regex.Escape)) + @")(?![a-z0-9])", RegexOptions.Compiled)))
        .ToArray();

    public static string? Infer(string? groupName)
    {
        var text = Normalize(groupName);
        if (text.Length == 0) return null;
        string? best = null;
        var bestIndex = int.MaxValue;
        foreach (var (province, pattern) in Compiled)
        {
            var m = pattern.Match(text);
            if (m.Success && m.Index < bestIndex) { best = province; bestIndex = m.Index; }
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
