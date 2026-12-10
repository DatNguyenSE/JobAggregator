namespace JobAggregator.DataAccess.Repositories;
/// <summary>
/// Place names used to find a province in free-text addresses (Facebook posts often write only the city,
/// e.g. "Rạch Giá", or the province after the 2025 merger, e.g. "An Giang (Kiên Giang cũ)").
/// Generated from job-aggregator-ui/src/assets/locations.json. Only district names that belong to exactly one
/// province are kept, so "Châu Thành" (many provinces) is not used.
/// </summary>
public static class ProvinceAreas
{
    /// <summary>Lower-case province name to lower-case place names inside it.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Places = new Dictionary<string, string[]>
    {
        ["hà nội"] = ["ba đình", "ba vì", "bắc từ liêm", "cầu giấy", "chương mỹ", "đan phượng", "đông anh", "đống đa", "gia lâm", "hà đông", "hai bà trưng", "hoài đức", "hoàn kiếm", "hoàng mai", "long biên", "mỹ đức", "nam từ liêm", "phú xuyên", "phúc thọ", "quốc oai", "sóc sơn", "tây hồ", "thạch thất", "thanh oai", "thanh trì", "thanh xuân", "thường tín", "ứng hòa"],
        ["tp.hcm"] = ["quận 1", "quận 3", "quận 4", "quận 5", "quận 6", "quận 7", "quận 8", "quận 10", "quận 11", "quận 12", "bình chánh", "bình thạnh", "cần giờ", "củ chi", "gò vấp", "hóc môn", "nhà bè", "phú nhuận", "tân bình", "thủ đức"],
        ["an giang"] = ["an phú", "châu đốc", "châu phú", "long xuyên", "thoại sơn", "tịnh biên", "tri tôn"],
        ["bà rịa - vũng tàu"] = ["bà rịa", "châu đức", "côn đảo", "đất đỏ", "long điền", "phú mỹ", "vũng tàu", "xuyên mộc"],
        ["bắc giang"] = ["hiệp hòa", "lạng giang", "lục nam", "lục ngạn", "sơn động", "tân yên", "việt yên", "yên dũng", "yên thế"],
        ["bắc kạn"] = ["ba bể", "bạch thông", "chợ đồn", "na rì", "ngân sơn", "pác nặm"],
        ["bạc liêu"] = ["đông hải", "giá rai", "hồng dân", "vĩnh lợi"],
        ["bắc ninh"] = ["gia bình", "lương tài", "quế võ", "thuận thành", "tiên du", "từ sơn", "yên phong"],
        ["bến tre"] = ["ba tri", "bình đại", "chợ lách", "giồng trôm", "mỏ cày", "thạnh phú"],
        ["bình dương"] = ["bắc tân uyên", "bàu bàng", "bến cát", "dầu tiếng", "dĩ an", "phú giáo", "thủ dầu một", "thuận an"],
        ["bình phước"] = ["bình long", "bù đăng", "bù đốp", "bù gia mập", "chơn thành", "đồng phú", "đồng xoài", "hớn quản", "lộc ninh", "phú riềng"],
        ["bình thuận"] = ["bắc bình", "đức linh", "hàm tân", "hàm thuận bắc", "hàm thuận nam", "la gi", "phan thiết", "phú quý", "tánh linh", "tuy phong"],
        ["bình định"] = ["an nhơn", "hoài ân", "hoài nhơn", "phù cát", "phù mỹ", "quy nhơn", "tây sơn", "tuy phước", "vân canh"],
        ["cà mau"] = ["cái nước", "đầm dơi", "năm căn", "ngọc hiển", "thới bình", "trần văn thời", "u minh"],
        ["cần thơ"] = ["bình thủy", "cái răng", "cờ đỏ", "ninh kiều", "ô môn", "thới lai", "thốt nốt"],
        ["cao bằng"] = ["bảo lạc", "hạ lang", "hà quảng", "hòa an", "nguyên bình", "phục hòa", "quảng uyên", "thạch an", "thông nông", "trà lĩnh", "trùng khánh"],
        ["gia lai"] = ["an khê", "ayun pa", "chư păh", "chư prông", "chư pưh", "chư sê", "đak đoa", "đak pơ", "đức cơ", "ia grai", "ia pa", "kbang", "kông chro", "krông pa", "mang yang", "phú thiện", "pleiku"],
        ["hà giang"] = ["bắc mê", "bắc quang", "đồng văn", "hoàng su phì", "mèo vạc", "quản bạ", "quang bình", "vị xuyên", "xín mần", "yên minh"],
        ["hà nam"] = ["bình lục", "duy tiên", "kim bảng", "lý nhân", "phủ lý", "thanh liêm"],
        ["hà tĩnh"] = ["cẩm xuyên", "can lộc", "đức thọ", "hồng lĩnh", "hương khê", "hương sơn", "kỳ anh", "lộc hà", "nghi xuân", "thạch hà", "vũ quang"],
        ["hải dương"] = ["bình giang", "cẩm giàng", "chí linh", "gia lộc", "kim thành", "kinh môn", "nam sách", "ninh giang", "thanh hà", "thanh miện", "tứ kỳ"],
        ["hải phòng"] = ["an dương", "bạch long vĩ", "cát hải", "dương kinh", "đồ sơn", "hải an", "hồng bàng", "kiến an", "kiến thụy", "lê chân", "ngô quyền", "thủy nguyên", "tiên lãng", "vĩnh bảo"],
        ["hậu giang"] = ["châu thành a", "long mỹ", "ngã bảy", "phụng hiệp", "vị thanh", "vị thủy"],
        ["hòa bình"] = ["cao phong", "đà bắc", "kim bôi", "lạc sơn", "lạc thủy", "lương sơn", "mai châu", "tân lạc", "yên thủy"],
        ["hưng yên"] = ["ân thi", "khoái châu", "kim động", "mỹ hào", "phù cừ", "tiên lữ", "văn giang", "văn lâm", "yên mỹ"],
        ["khánh hòa"] = ["cam lâm", "cam ranh", "diên khánh", "khánh sơn", "khánh vĩnh", "nha trang", "ninh hòa", "trường sa", "vạn ninh"],
        ["kiên giang"] = ["an biên", "an minh", "giang thành", "giồng riềng", "gò quao", "hà tiên", "hòn đất", "kiên hải", "kiên lương", "phú quốc", "rạch giá", "tân hiệp", "u minh thượng", "vĩnh thuận"],
        ["kon tum"] = ["đak glêi", "đak hà", "đak tô", "kon plông", "kon rẫy", "ngọc hồi", "sa thầy", "tu mơ rông"],
        ["lai châu"] = ["mường tè", "phong thổ", "sìn hồ", "tam đường", "than uyên"],
        ["lâm đồng"] = ["bảo lộc", "cát tiên", "di linh", "đạ huoai", "đà lạt", "đạ tẻh", "đam rông", "đơn dương", "đức trọng", "lạc dương", "lâm hà"],
        ["lạng sơn"] = ["bắc sơn", "bình gia", "cao lộc", "chi lăng", "đình lập", "hữu lũng", "lộc bình", "tràng định", "văn lãng", "văn quan"],
        ["lào cai"] = ["bắc hà", "bảo thắng", "bảo yên", "bát xát", "mường khương", "sa pa", "si ma cai", "văn bàn"],
        ["long an"] = ["bến lức", "cần đước", "cần giuộc", "đức hòa", "đức huệ", "mộc hóa", "tân an", "tân hưng", "tân thạnh", "tân trụ", "thạnh hóa", "thủ thừa", "vĩnh hưng"],
        ["nam định"] = ["giao thủy", "hải hậu", "mỹ lộc", "nam trực", "nghĩa hưng", "trực ninh", "vụ bản", "xuân trường", "ý yên"],
        ["nghệ an"] = ["anh sơn", "con cuông", "cửa lò", "diễn châu", "đô lương", "hưng nguyên", "nam đàn", "nghi lộc", "nghĩa đàn", "quế phong", "quỳ châu", "quỳ hợp", "quỳnh lưu", "tân kỳ", "thái hòa", "thanh chương", "tương dương", "yên thành"],
        ["ninh bình"] = ["gia viễn", "hoa lư", "kim sơn", "nho quan", "tam điệp", "yên khánh", "yên mô"],
        ["ninh thuận"] = ["bác ái", "ninh hải", "ninh phước", "ninh sơn", "phan rang", "thuận bắc", "thuận nam"],
        ["phú thọ"] = ["cẩm khê", "đoan hùng", "hạ hòa", "lâm thao", "phù ninh", "tân sơn", "thanh ba", "thanh sơn", "thanh thủy", "việt trì", "yên lập"],
        ["phú yên"] = ["đông hòa", "đồng xuân", "phú hòa", "sơn hòa", "sông cầu", "sông hinh", "tây hòa", "tuy an", "tuy hòa"],
        ["quảng bình"] = ["ba đồn", "bố trạch", "đồng hới", "lệ thủy", "minh hóa", "quảng trạch", "tuyên hóa"],
        ["quảng nam"] = ["bắc trà my", "duy xuyên", "đại lộc", "điện bàn", "đông giang", "hiệp đức", "hội an", "nam giang", "nam trà my", "nông sơn", "núi thành", "phú ninh", "phước sơn", "quế sơn", "tam kỳ", "tây giang", "thăng bình", "tiên phước"],
        ["quảng ngãi"] = ["ba tơ", "bình sơn", "đức phổ", "lý sơn", "minh long", "mộ đức", "nghĩa hành", "sơn hà", "sơn tịnh", "tây trà", "trà bồng", "tư nghĩa"],
        ["quảng ninh"] = ["ba chẽ", "bình liêu", "cẩm phả", "cô tô", "đầm hà", "đông triều", "hạ long", "hải hà", "hoành bồ", "móng cái", "quảng yên", "tiên yên", "uông bí", "vân đồn", "yên hưng"],
        ["quảng trị"] = ["cam lộ", "cồn cỏ", "đakrông", "đông hà", "gio linh", "hải lăng", "hướng hóa", "triệu phong", "vĩnh linh"],
        ["sóc trăng"] = ["cù lao dung", "kế sách", "long phú", "mỹ tú", "mỹ xuyên", "ngã năm", "thạnh trị", "trần đề", "vĩnh châu"],
        ["sơn la"] = ["bắc yên", "mai sơn", "mộc châu", "mường la", "phù yên", "quỳnh nhai", "sông mã", "sốp cộp", "thuận châu", "yên châu"],
        ["tây ninh"] = ["bến cầu", "dương minh châu", "gò dầu", "hòa thành", "tân biên", "trảng bàng"],
        ["thái bình"] = ["đông hưng", "hưng hà", "kiến xương", "quỳnh phụ", "thái thụy", "tiền hải", "vũ thư"],
        ["thái nguyên"] = ["đại từ", "định hóa", "đồng hỷ", "phổ yên", "phú bình", "phú lương", "sông công", "võ nhai"],
        ["thanh hóa"] = ["bá thước", "bỉm sơn", "cẩm thủy", "đông sơn", "hà trung", "hậu lộc", "hoằng hóa", "lang chánh", "mường lát", "nga sơn", "ngọc lặc", "như thanh", "như xuân", "nông cống", "quan hóa", "quan sơn", "quảng xương", "sầm sơn", "thạch thành", "thiệu hóa", "thọ xuân", "thường xuân", "tĩnh gia", "triệu sơn", "vĩnh lộc", "yên định"],
        ["thừa thiên huế"] = ["a lưới", "hương thủy", "hương trà", "nam đông", "phú lộc", "phú vang", "quảng điền"],
        ["tiền giang"] = ["cái bè", "cai lậy", "chợ gạo", "gò công", "gò công đông", "gò công tây", "mỹ tho", "tân phú đông", "tân phước"],
        ["trà vinh"] = ["càng long", "cầu kè", "cầu ngang", "duyên hải", "tiểu cần", "trà cú"],
        ["tuyên quang"] = ["chiêm hóa", "hàm yên", "lâm bình", "nà hang", "sơn dương", "yên sơn"],
        ["vĩnh long"] = ["bình minh", "long hồ", "mang thít", "tam bình", "trà ôn", "vũng liêm"],
        ["vĩnh phúc"] = ["bình xuyên", "lập thạch", "phúc yên", "sông lô", "tam dương", "tam đảo", "vĩnh tường", "vĩnh yên", "yên lạc"],
        ["yên bái"] = ["lục yên", "mù cang chải", "nghĩa lộ", "trạm tấu", "trấn yên", "văn chấn", "văn yên", "yên bình"],
        ["đà nẵng"] = ["cẩm lệ", "hải châu", "hòa vang", "hoàng sa", "liên chiểu", "ngũ hành sơn", "sơn trà", "thanh khê"],
        ["đắk lắk"] = ["buôn ðôn", "buôn hồ", "buôn ma thuột", "cư kuin", "cư m'gar", "đak mil", "đak nông", "đắk r'lấp", "ea h'leo", "ea kar", "ea súp", "krông ana", "krông bông", "krông buk", "krông năng", "krông pắc", "m'drăk"],
        ["đắk nông"] = ["dak rlấp", "đắk glong", "đắk mil", "đắk song", "gia nghĩa", "tuy đức"],
        ["điện biên"] = ["điện biên đông", "mường ảng", "mường chà", "mường lay", "mường nhé", "nậm pồ", "tủa chùa", "tuần giáo"],
        ["đồng nai"] = ["biên hòa", "cẩm mỹ", "định quán", "long khánh", "long thành", "nhơn trạch", "thống nhất", "trảng bom", "vĩnh cửu", "xuân lộc"],
        ["đồng tháp"] = ["cao lãnh", "hồng ngự", "lai vung", "lấp vò", "sa đéc", "tân hồng", "thanh bình", "tháp mười"],
    };

    /// <summary>
    /// Provinces merged in 2025 (Nghị quyết 202/2025/QH15): the new province name to the old provinces it absorbed.
    /// Choosing the new name also matches its old provinces. Choosing an absorbed old name matches only that old area.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Merged = new Dictionary<string, string[]>
    {
        ["tuyên quang"] = ["hà giang"], ["lào cai"] = ["yên bái"], ["thái nguyên"] = ["bắc kạn"],
        ["phú thọ"] = ["vĩnh phúc", "hòa bình"], ["bắc ninh"] = ["bắc giang"], ["hưng yên"] = ["thái bình"],
        ["hải phòng"] = ["hải dương"], ["ninh bình"] = ["hà nam", "nam định"], ["quảng trị"] = ["quảng bình"],
        ["đà nẵng"] = ["quảng nam"], ["quảng ngãi"] = ["kon tum"], ["gia lai"] = ["bình định"],
        ["khánh hòa"] = ["ninh thuận"], ["lâm đồng"] = ["đắk nông", "bình thuận"], ["đắk lắk"] = ["phú yên"],
        ["tp.hcm"] = ["bà rịa - vũng tàu", "bình dương"], ["đồng nai"] = ["bình phước"], ["tây ninh"] = ["long an"],
        ["cần thơ"] = ["sóc trăng", "hậu giang"], ["vĩnh long"] = ["bến tre", "trà vinh"], ["đồng tháp"] = ["tiền giang"],
        ["cà mau"] = ["bạc liêu"], ["an giang"] = ["kiên giang"],
    };

    /// <summary>The province itself plus any old provinces merged into it.</summary>
    public static string[] Area(string province)
    {
        var name = Canonical(province);
        return Merged.TryGetValue(name, out var olds) ? [name, .. olds] : [name];
    }

    /// <summary>The new province an old one was merged into, or null.</summary>
    public static string? Parent(string province)
    {
        var name = Canonical(province);
        return Merged.FirstOrDefault(pair => pair.Value.Contains(name)).Key;
    }

    /// <summary>
    /// Structured province values that are NOT this area. A location tagged with one of them is somewhere else,
    /// so its address text is not searched for place names (a street called "Hai Bà Trưng" in Đà Nẵng is not Hà Nội).
    /// </summary>
    public static string[] OtherProvinces(string province)
    {
        var own = Area(province).Append(Parent(province)).OfType<string>()
            .SelectMany(JobSearchQuery.ProvinceAliases).ToHashSet();
        return Places.Keys.Concat(Merged.Keys).Distinct().SelectMany(JobSearchQuery.ProvinceAliases)
            .Where(name => !own.Contains(name)).Distinct().ToArray();
    }

    /// <summary>Lower-case words that point to the area in free text: province names (with aliases) and its places.</summary>
    public static string[] Terms(string province)
    {
        var terms = new List<string>();
        foreach (var area in Area(province))
        {
            terms.AddRange(JobSearchQuery.ProvinceAliases(area));
            if (Places.TryGetValue(area, out var places)) terms.AddRange(places);
        }
        // "Tỉnh X" / "Thành phố X" already contain "x", so the bare names are enough for a contains-match.
        return terms.Where(t => !t.StartsWith("tỉnh ") && !t.StartsWith("thành phố ")).Distinct().ToArray();
    }

    private static string Canonical(string province)
    {
        var name = province.Trim().ToLowerInvariant();
        if (JobSearchQuery.ProvinceAliases("tp.hcm").Contains(name)) return "tp.hcm";
        if (name is "huế" or "thành phố huế" or "tp huế") return "thừa thiên huế";
        return name.StartsWith("tỉnh ") ? name[5..] : name.StartsWith("thành phố ") ? name[10..] : name;
    }
}