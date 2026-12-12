using JobAggregator.BusinessLogic.Services.Matching;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

/// <summary>The "Lọc theo hồ sơ" matchers: occupations, skills, shifts and salary. No database: run with --profile-filter.</summary>
static class ProfileFilterChecks
{
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }

    static bool SameSet(IEnumerable<string> actual, params string[] expected) =>
        actual.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x));

    public static Task RunAsync()
    {
        Skills();
        Occupations();
        Shifts();
        Salary();
        Provinces();
        Catalog();
        Translation();
        Console.WriteLine($"{checks} profile filter checks passed.");
        return Task.CompletedTask;
    }

    static void Skills()
    {
        Check(SameSet(SkillPhrases.Normalize(["Thành thạo Excel", "Giao tiếp tốt", "excel"]), "excel", "giao tiếp"),
            "Skills: filler words are dropped and duplicates merged");
        Check(SkillPhrases.Normalize(["Có kinh nghiệm bán hàng"]).Single() == "bán hàng", "Skills: leading filler is dropped");
        Check(SkillPhrases.Normalize(["Chăm chỉ"]).Single() == "chăm chỉ", "Skills: a plain skill is kept");
        Check(SkillPhrases.Normalize(["tốt"]).Single() == "tốt", "Skills: a lone filler word is not reduced to nothing");
        Check(SkillPhrases.Normalize(Enumerable.Range(0, 30).Select(i => "kỹ năng số " + i)).Length == SkillPhrases.MaxPhrases,
            "Skills: at most ten phrases");
        var predicate = SkillPhrases.Predicate(["excel", "giao tiếp"]).Compile();
        Check(predicate(new JobPost { Title = "Nhân viên Excel" }), "Skills: found in the title");
        Check(predicate(new JobPost { Title = "x", Requirements = "Giao tiếp TỐT" }), "Skills: found in the requirements, any case");
        Check(predicate(new JobPost { Title = "x", Roles = ["Nhập liệu Excel"] }), "Skills: found in a role");
        Check(!predicate(new JobPost { Title = "Bảo vệ", JobInfo = "Trực ca đêm" }), "Skills: a job without any skill is hidden");
    }

    static void Occupations()
    {
        var predicate = OccupationMatch.Predicate(["Marketing", "IT Phần mềm"]).Compile();
        Check(predicate(new JobPost { Title = "x", Occupations = ["IT Phần mềm", "Hành chính - Thư ký"] }), "Occupations: any chosen label matches");
        Check(!predicate(new JobPost { Title = "x", Occupations = ["Kế toán"] }), "Occupations: another label is hidden");
        Check(!predicate(new JobPost { Title = "x" }), "Occupations: a job with no label is hidden");
    }

    static void Shifts()
    {
        Check(SameSet(ShiftMatcher.Parse("6h30-12h", null).TimesOfDay, "morning"), "Shifts: 6h30-12h is a morning shift");
        Check(SameSet(ShiftMatcher.Parse("7h30 - 17h30", "Thứ 2 – Thứ 6").TimesOfDay, "morning", "afternoon"), "Shifts: 7h30-17h30 covers morning and afternoon");
        Check(SameSet(ShiftMatcher.Parse("Sáng: 6h30-12h\nChiều: 12h-18h\nTối: 18h-23h30", null).TimesOfDay, "morning", "afternoon", "evening"),
            "Shifts: three listed shifts");
        Check(ShiftMatcher.Parse("17h đến 00h", null).TimesOfDay.Contains("evening"), "Shifts: a range ending at midnight is an evening shift");
        Check(SameSet(ShiftMatcher.Parse("8-17h", null).TimesOfDay, "morning", "afternoon"), "Shifts: 8-17h is read with the h on one side");
        Check(ShiftMatcher.Parse("10:00 đến 18:00 hằng ngày", null).Weekend == true, "Shifts: 'hằng ngày' includes the weekend");
        Check(ShiftMatcher.Parse(null, "Thứ 2 - Thứ 7").Weekend == true, "Shifts: Monday to Saturday includes the weekend");
        Check(ShiftMatcher.Parse(null, "T2-T6, nghỉ CN").Weekend == false, "Shifts: Monday to Friday with Sunday off has no weekend");
        Check(ShiftMatcher.Parse(null, "Thứ 2 - Thứ 6").Weekend == false, "Shifts: Monday to Friday has no weekend");
        Check(ShiftMatcher.Parse("8h-17h", null).Weekend is null, "Shifts: no days stated means unknown");
        Check(ShiftMatcher.Parse(null, "Thứ 2 - 7").TimesOfDay.Count == 0, "Shifts: day numbers are not read as times");
        Check(ShiftMatcher.Parse("Xoay ca linh hoạt", null).Flexible, "Shifts: rotating shifts are flexible");
        Check(ShiftMatcher.Parse("Tối thiểu 4 tiếng", null).TimesOfDay.Count == 0, "Shifts: 'tối thiểu' is not an evening shift");

        Check(!ShiftMatcher.Matches("13h-17h", null, ["morning"]), "Shifts: an afternoon job does not fit a morning wish");
        Check(ShiftMatcher.Matches("7h-12h", null, ["morning"]), "Shifts: a morning job fits a morning wish");
        Check(ShiftMatcher.Matches(null, null, ["morning"]), "Shifts: a job with no hours is kept");
        Check(!ShiftMatcher.Matches("13h-17h", "Thứ 2 - Thứ 6", ["morning", "weekend"]), "Shifts: hidden only when every wish is ruled out");
        Check(ShiftMatcher.Matches("13h-17h", "Thứ 2 - Thứ 7", ["morning", "weekend"]), "Shifts: one matching wish is enough");
        Check(ShiftMatcher.Matches("8h-17h", null, ["weekend"]), "Shifts: unknown weekend is kept");
        Check(ShiftMatcher.Matches("13h-17h", null, ["flexible"]), "Shifts: a flexible wish accepts everything");
        Check(ShiftMatcher.Matches("Xoay ca", null, ["evening"]), "Shifts: a rotating job fits any wish");
        Check(ShiftMatcher.Matches("13h-17h", null, []) && ShiftMatcher.Matches("13h-17h", null, ["nonsense"]), "Shifts: no valid wish means no filter");
    }

    static void Salary()
    {
        Check(SalaryMatcher.Parse("8000000 - 12000000 VNĐ") == new SalaryRange(8_000_000, 12_000_000, "month"), "Salary: plain VND range is monthly");
        Check(SalaryMatcher.Parse("27k/h") == new SalaryRange(27_000, 27_000, "hour"), "Salary: 27k/h is hourly");
        Check(SalaryMatcher.Parse("30.000 đồng/giờ") == new SalaryRange(30_000, 30_000, "hour"), "Salary: thousands separators and 'giờ'");
        Check(SalaryMatcher.Parse("10-15 triệu/tháng") == new SalaryRange(10_000_000, 15_000_000, "month"), "Salary: the unit applies to both ends");
        Check(SalaryMatcher.Parse("8tr-12tr") == new SalaryRange(8_000_000, 12_000_000, "month"), "Salary: tr suffix");
        Check(SalaryMatcher.Parse("8 - 20+ triệu/tháng (Không lương cứng)") == new SalaryRange(8_000_000, 20_000_000, "month"), "Salary: a plus sign before the unit is read");
        Check(SalaryMatcher.Parse("500000 - 5000000 VNĐ")?.Period == "month", "Salary: a range that reaches a million is monthly");
        Check(SalaryMatcher.Parse("1,5 triệu") == new SalaryRange(1_500_000, 1_500_000, "month"), "Salary: decimal comma");
        Check(SalaryMatcher.Parse("Từ 8 triệu") == new SalaryRange(8_000_000, null, "month"), "Salary: 'từ' leaves the top open");
        Check(SalaryMatcher.Parse("Up to 55M gross/tháng") == new SalaryRange(null, 55_000_000, "month"), "Salary: 'up to' leaves the bottom open");
        Check(SalaryMatcher.Parse("Lương cơ bản: 3.000.000 - 4.000.000vnd+\nTiền tua: 100-200k/tu") == new SalaryRange(3_000_000, 4_000_000, "month"),
            "Salary: only the first line's salary counts");
        Check(SalaryMatcher.Parse("100-200k/tu")?.Period is null, "Salary: per-tip pay has no comparable period");
        Check(SalaryMatcher.Parse("Thỏa thuận") is null && SalaryMatcher.Parse(null) is null && SalaryMatcher.Parse("8 tiếng/ngày") is null,
            "Salary: nothing readable gives null");

        Check(SalaryMatcher.Matches("8000000 - 12000000 VNĐ", 9_000_000, 15_000_000, "month"), "Salary: overlapping ranges match");
        Check(!SalaryMatcher.Matches("8000000 - 12000000 VNĐ", 13_000_000, 20_000_000, "month"), "Salary: a job that pays less than the minimum is hidden");
        Check(!SalaryMatcher.Matches("8000000 - 12000000 VNĐ", null, 5_000_000, "month"), "Salary: a job that pays more than the maximum is hidden");
        Check(!SalaryMatcher.Matches("8000000 - 12000000 VNĐ", 15_000_000, null, "month"), "Salary: only a minimum also filters");
        Check(SalaryMatcher.Matches("Từ 8 triệu", 20_000_000, null, "month"), "Salary: an open-ended job can meet a high minimum");
        Check(SalaryMatcher.Matches("27k/h", 8_000_000, 12_000_000, "month"), "Salary: a different period cannot be compared, so it is kept");
        Check(!SalaryMatcher.Matches("27k/h", 30_000, 40_000, "hour"), "Salary: same period, too low");
        Check(SalaryMatcher.Matches("27k/h", 20_000, 30_000, "hour"), "Salary: same period, inside the range");
        Check(SalaryMatcher.Matches("Thỏa thuận", 8_000_000, 12_000_000, "month"), "Salary: an unreadable salary is kept");
        Check(SalaryMatcher.Matches("27k/h", null, null, null) && !SalaryMatcher.IsWanted(null, 0), "Salary: no wish means no filter");
    }

    static void Provinces()
    {
        static JobPost Job(string? location, string? province = null, string? address = null) => new()
        {
            Platform = "facebook", Title = "x", SearchKeyword = new SearchKeyword { Keyword = "" }, Location = location,
            Locations = province == null && address == null ? [] : [new JobLocation { Province = province, ExactAddress = address }],
        };
        static bool In(string where, JobPost job) =>
            JobAggregator.DataAccess.Repositories.JobSearchQuery.Apply(new[] { job }.AsQueryable(), "", where, "", null, null).Any();
        Check(In("Kiên Giang", Job("Rạch Giá, Tỉnh Kiên Giang", "Kiên Giang")), "Province: structured province matches");
        Check(In("Kiên Giang", Job("Trung tâm Rạch Giá")), "Province: a city name in the text matches its province");
        Check(In("Kiên Giang", Job("Rạch Giá", "Rạch Giá")), "Province: a city stored as the province matches");
        Check(In("Kiên Giang", Job(null, "An Giang", "Lê Hồng Phong, Rạch Giá, An Giang (Kiên Giang cũ)")),
            "Province: the merged new province with an old-area address matches");
        Check(!In("Kiên Giang", Job("Long Xuyên", "An Giang", "Long Xuyên, An Giang")), "Province: the rest of the new province does not match the old one");
        Check(In("An Giang", Job("Rạch Giá")), "Province: the new province includes the old one merged into it");
        Check(!In("Hà Nội", Job(null, "Đà Nẵng", "12 Hai Bà Trưng, Đà Nẵng")), "Province: a street name in another tagged province does not match");
        Check(!In("Kiên Giang", Job("Quận 1, TP.HCM")), "Province: another province does not match");
        var tagged = Job("Rạch Giá, Kiên Giang", "Kiên Giang");
        tagged.Locations.First().District = "Rạch Giá";
        Check(In("Rạch Giá, Kiên Giang", tagged), "District: structured province and district match");
        Check(In("Rạch Giá, Kiên Giang", Job("Trung tâm Rạch Giá")), "District: the district named in the text matches");
        Check(In("Rạch Giá, Kiên Giang", Job(null, "Kiên Giang", "Phường An Hòa, TP. Rạch Giá, Tỉnh Kiên Giang")), "District: the district in the address matches");
        Check(In("Rạch Giá, An Giang", Job(null, "An Giang", "Lê Hồng Phong, Rạch Giá, An Giang (Kiên Giang cũ)")),
            "District: the district under the merged province matches");
        Check(!In("Hà Tiên, Kiên Giang", Job("Trung tâm Rạch Giá")), "District: another district of the province does not match");
        Check(!In("Rạch Giá, Kiên Giang", Job(null, "Đà Nẵng", "12 Rạch Giá, Đà Nẵng")), "District: the name in another province does not match");
        Check(In("Quận 1, TP.HCM", Job("Quận 1, TP.HCM")), "District: Quận 1 matches itself");
        Check(!In("Quận 1, TP.HCM", Job("Quận 10, TP.HCM")), "District: Quận 1 does not match Quận 10");
        Check(!In("Quận 1, TP.HCM", Job("Số 1 Lê Lợi, TP.HCM")), "District: a house number is not Quận 1");
        // Keyword search also reads the company name (the search box says "Tìm việc, công ty, địa điểm…").
        var hasaki = Job("Rạch Giá");
        hasaki.Title = "Nhân viên mỹ phẩm";
        hasaki.EmployerName = "Hasaki";
        Check(JobAggregator.DataAccess.Repositories.JobSearchQuery.Apply(new[] { hasaki }.AsQueryable(), "hasaki", "", "", null, null).Any(),
            "Keyword: the company name matches");
        Check(new[] { hasaki }.AsQueryable().Where(JobAggregator.DataAccess.Repositories.FacebookJobKeyword.Build("Hasaki")).Any(),
            "Keyword: the company name matches Facebook posts");
        Check(!JobAggregator.DataAccess.Repositories.JobSearchQuery.Apply(new[] { hasaki }.AsQueryable(), "vikkafe", "", "", null, null).Any(),
            "Keyword: another company does not match");
    }

    static void Catalog()
    {
        // The single location list (locations.json) behind the scraper ids, filters and group guesses.
        var catalog = JobAggregator.DataAccess.Locations.LocationCatalog.Provinces;
        Check(catalog.Count == 65 && catalog.Sum(p => p.Districts.Length) == 707, "Catalog: 65 provinces and 707 districts load");
        Check(catalog.SelectMany(p => p.Districts).Select(d => d.Vieclam24hId).Distinct().Count() == 707, "Catalog: every district has its own Vieclam24h id");
        Check(JobAggregator.DataAccess.Locations.LocationCatalog.Vieclam24hProvinceIds["Sài Gòn"] == 122, "Catalog: aliases map to the Vieclam24h id");
        var dongDa = JobAggregator.DataAccess.Locations.LocationCatalog.FindDistrict(73, "Đống Đa")!.Value;
        Check(JobAggregator.DataAccess.Locations.LocationCatalog.Vieclam24hDistrictPath(dongDa.Province, dongDa.District) == "viec-lam-dong-da-ha-noi-d237.html",
            "Catalog: the district URL is built from its id");
        Check(JobAggregator.DataAccess.Locations.LocationCatalog.FindDistrict(124, "Châu Thành")!.Value.District.Vieclam24hId == 659,
            "Catalog: a shared district name picks the one in the chosen province");
        Check(JobAggregator.DataAccess.Locations.LocationCatalog.Vieclam24hProvincePath(73) == "viec-lam-ha-noi-p73.html", "Catalog: the province URL is built from its id");
        const string page = "<head><link rel=\"canonical\" href=\"https://vieclam24h.vn/viec-lam-quan-dong-da-ha-noi-d237.html\"/></head>";
        Check(JobAggregator.BusinessLogic.Services.Scrapers.ViecLam24hScraper.LocationMarker("https://vieclam24h.vn/viec-lam-dong-da-ha-noi-d237.html?q=x") == "-d237.html", "Scraper: the URL id is read");
        Check(JobAggregator.BusinessLogic.Services.Scrapers.ViecLam24hScraper.PageMatchesLocation(page, "-d237.html"), "Scraper: the right area page passes");
        Check(!JobAggregator.BusinessLogic.Services.Scrapers.ViecLam24hScraper.PageMatchesLocation(page, "-d999.html"), "Scraper: another area page is flagged");
        Check(!JobAggregator.BusinessLogic.Services.Scrapers.ViecLam24hScraper.PageMatchesLocation("<head></head>", "-d237.html"), "Scraper: a page without canonical is flagged");
        Check(JobAggregator.BusinessLogic.Services.Scraping.GroupProvinceInference.Infer("Việc làm Vĩnh Long") == "Vĩnh Long",
            "Catalog: the longer group alias wins (Vĩnh Long is not Nghệ An)");
        Check(JobAggregator.BusinessLogic.Services.Scraping.GroupProvinceInference.Infer("Việc làm Vinh Nghệ An") == "Nghệ An", "Catalog: Vinh still means Nghệ An");
    }

    static void Translation()
    {
        // The SQL predicates must translate to PostgreSQL. ToQueryString builds the SQL without connecting.
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Username=none").Options;
        using var db = new AppDbContext(options);
        var occupationSql = db.JobPosts.Where(OccupationMatch.Predicate(["Marketing", "IT Phần mềm"])).ToQueryString();
        Check(occupationSql.Contains("Occupations"), "Translation: the occupation filter becomes SQL");
        var skillSql = db.JobPosts.Where(SkillPhrases.Predicate(["excel", "giao tiếp"])).ToQueryString();
        Check(skillSql.Contains("Requirements") && skillSql.Contains("Roles"), "Translation: the skill filter becomes SQL");
        // "All sources" keyword rule: each platform uses its own keyword match.
        System.Linq.Expressions.Expression<Func<JobPost, bool>> isFacebook = j => j.Platform.ToLower() == "facebook";
        System.Linq.Expressions.Expression<Func<JobPost, bool>> other = j => j.Title.ToLower().Contains("sale");
        var perPlatform = PredicateBuilder.AnyOf<JobPost>([
            PredicateBuilder.AllOf(isFacebook, JobAggregator.DataAccess.Repositories.FacebookJobKeyword.Build("sale")),
            PredicateBuilder.AllOf(j => j.Platform.ToLower() != "facebook", other)]);
        var perPlatformSql = db.JobPosts.Where(perPlatform).ToQueryString();
        var provinceSql = JobAggregator.DataAccess.Repositories.JobSearchQuery.Apply(db.JobPosts, "", "Kiên Giang", "", null, null).ToQueryString();
        Check(provinceSql.Contains("ExactAddress"), "Translation: the province text match becomes SQL");
        Check(perPlatformSql.Contains("facebook") && perPlatformSql.Contains("OR"), "Translation: all-sources keyword rule becomes SQL");
    }
}
