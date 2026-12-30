using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.ApplyByEmail;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Infrastructure.Scraping;
using JobAggregator.Infrastructure.Ai;

/// <summary>Email, subject and note "how to apply" extraction from Facebook posts. No database: run with --apply-contact.</summary>
static class ApplyContactChecks
{
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }

    // The sample post the feature was designed from.
    const string DjPost = """
        D&J TUYỂN IT SUPPORT & POS SYSTEM SPECIALIST | REMOTE | $1,000+

        💰 Lương từ $1,000/tháng | 🏠 Remote | 📅 T2–T6
        🔧 Công việc:
        Support hệ thống POS, xử lý lỗi & hỗ trợ khách hàng
        ===================================
        📩 ỨNG TUYỂN: vuhuyentrang.hr08@gmail.com
        📱 Zalo: 0339.432.783
        📌 Tiêu đề: [D&J - Họ và tên]
        """;

    public static async Task RunAsync()
    {
        Emails();
        Subjects();
        Notes();
        await Extraction();
        Console.WriteLine($"{checks} apply contact checks passed.");
    }

    static void Emails()
    {
        Check(ApplyContact.NormalizeEmail(" HR.Team@Example.COM ") == "hr.team@example.com", "Email: trimmed and lower-cased");
        Check(ApplyContact.NormalizeEmail("mailto:jobs@example.vn") == "jobs@example.vn", "Email: mailto prefix dropped");
        Check(ApplyContact.NormalizeEmail("jobs@example.vn.") == "jobs@example.vn", "Email: trailing sentence dot dropped");
        foreach (var bad in new[] { "", "not-an-email", "a@b", "a..b@example.com", "a@example", "ứng@viên.vn", "x@-bad.com",
            new string('a', 65) + "@example.com", "a@" + new string('b', 250) + ".com", "a b@example.com" })
            Check(ApplyContact.NormalizeEmail(bad) is null, $"Email: '{(bad.Length > 30 ? bad[..30] + "…" : bad)}' refused");

        Check(ApplyContact.FindEmails(DjPost).SequenceEqual(["vuhuyentrang.hr08@gmail.com"]), "Email: found in the sample post");
        Check(ApplyContact.FindEmails("Mail: A@x.vn hoặc a@x.vn, b@y.com").SequenceEqual(["a@x.vn", "b@y.com"]),
            "Email: every address once, in order");
        Check(ApplyContact.FindEmails("Liên hệ 0901234567 hoặc inbox").Count == 0, "Email: none in a post without one");

        const string text = "Công ty ABC, website info@abc.vn. Gửi CV về tuyendung@abc.vn nhé";
        Check(ApplyContact.ResolveEmail("tuyendung@abc.vn", text, false) == "tuyendung@abc.vn", "Resolve: model answer in the text is kept");
        Check(ApplyContact.ResolveEmail("TuyenDung@ABC.vn", text, false) == "tuyendung@abc.vn", "Resolve: model answer in another case is kept");
        Check(ApplyContact.ResolveEmail("hr@abc.com", text, false) == "tuyendung@abc.vn",
            "Resolve: invented address replaced by the one after the CV cue");
        Check(ApplyContact.ResolveEmail("", text, false) == "tuyendung@abc.vn", "Resolve: missed address taken from the text");
        Check(ApplyContact.ResolveEmail("", "Mail a@x.vn, b@y.vn", false) == "a@x.vn", "Resolve: no cue means the first address");
        Check(ApplyContact.ResolveEmail("hr@abc.com", "Tuyển gấp, xem ảnh", false) is null,
            "Resolve: invented address dropped when the text has none");
        Check(ApplyContact.ResolveEmail("hr@abc.com", "Tuyển gấp, xem ảnh", true) == "hr@abc.com",
            "Resolve: address read from the banner is kept when the text has none");
        Check(ApplyContact.ResolveEmail("not an email", "Xem ảnh", true) is null, "Resolve: invalid banner address dropped");
    }

    static void Subjects()
    {
        Check(ApplyContact.NormalizeSubject("[D&J - Họ và tên]") == "[D&J - {{ho_ten}}]", "Subject: sample name part becomes {{ho_ten}}");
        Check(ApplyContact.NormalizeSubject("[D&J - {{ho_ten}}]") == "[D&J - {{ho_ten}}]", "Subject: model placeholder kept as is");
        Check(ApplyContact.NormalizeSubject("[D&J - {{ HO_TEN }}]") == "[D&J - {{ho_ten}}]", "Subject: placeholder spacing and case fixed");
        Check(ApplyContact.NormalizeSubject("HỌ TÊN - VỊ TRÍ ỨNG TUYỂN") == "{{ho_ten}} - {{vi_tri}}", "Subject: upper case phrases");
        Check(ApplyContact.NormalizeSubject("Ứng tuyển vị trí IT Support - Họ tên") == "Ứng tuyển vị trí IT Support - {{ho_ten}}",
            "Subject: 'vị trí' inside a sentence is left alone");
        Check(ApplyContact.NormalizeSubject("[ABC] Vị trí - Tên") == "[ABC] {{vi_tri}} - {{ho_ten}}", "Subject: bare words as whole segments");
        Check(ApplyContact.NormalizeSubject("Tên công ty - Họ tên") == "Tên công ty - {{ho_ten}}", "Subject: 'Tên công ty' is not a name slot");
        Check(ApplyContact.NormalizeSubject("Apply_<Full name>_Sales") == "Apply_{{ho_ten}}_Sales", "Subject: <Full name> wrapper dropped");
        Check(ApplyContact.NormalizeSubject("CV {{company}} - {{ho_ten}}") == "CV company - {{ho_ten}}", "Subject: unknown placeholder loses its braces");
        Check(ApplyContact.NormalizeSubject("\"[X] - Họ tên\"") == "[X] - {{ho_ten}}", "Subject: surrounding quotes dropped");
        Check(ApplyContact.NormalizeSubject("Line one\r\nBcc: evil@example.com") == "Line one Bcc: evil@example.com",
            "Subject: line breaks removed so it cannot add a header");
        Check(ApplyContact.NormalizeSubject("Photên Hồ Chí Minh") == "Photên Hồ Chí Minh", "Subject: no match inside other words");
        Check(ApplyContact.NormalizeSubject("   ") is null && ApplyContact.NormalizeSubject(new string('x', 301)) is null,
            "Subject: empty or too long is dropped");
    }

    static void Notes()
    {
        Check(ApplyContact.NormalizeNote("  Gửi CV PDF\n kèm ảnh  ") == "Gửi CV PDF kèm ảnh", "Note: one tidy line");
        Check(ApplyContact.NormalizeNote(new string('x', 1500))!.Length == ApplyContact.MaxNoteLength, "Note: cut to the limit");
        Check(ApplyContact.NormalizeNote("") is null, "Note: empty is null");
    }

    static async Task Extraction()
    {
        using var bedrock = new FakeBedrock();
        var extractor = new FacebookJobExtractor(new BedrockLanguageModel(bedrock), new FacebookImageLoader());
        var post = new FacebookRawPost { ExternalId = "dj", SourceUrl = "https://www.facebook.com/groups/1/posts/2/", PostedDate = "2026-12-01", Text = DjPost };
        Check(FacebookJobExtractor.ExtractionPrompt.Contains("\"ContactEmail\":\"\"") &&
              FacebookJobExtractor.ExtractionPrompt.Contains("{{ho_ten}}"), "Prompt: schema and placeholder rule sent to the model");
        Check(FacebookJobExtractor.ExtractionVersion != "facebook-v4-experience-seniority", "Version bumped so stored posts are re-extracted");

        bedrock.Output = """
            [{"Title":"IT Support & POS System Specialist","ContactPhone":"0339.432.783",
              "ContactEmail":"vuhuyentrang.hr08@gmail.com","ApplySubject":"[D&J - Họ và tên]","ApplyNote":""}]
            """;
        var job = (await extractor.ExtractAsync(new() { Posts = [post] }, new())).Single();
        Check(job.ContactEmail == "vuhuyentrang.hr08@gmail.com" && job.ApplySubject == "[D&J - {{ho_ten}}]" && job.ApplyNote is null,
            "Sample post: email and subject template extracted");
        Check(job.ContactPhone == "0339.432.783", "Sample post: Zalo number kept as the phone with its leading zero");

        bedrock.Output = """[{"Title":"IT Support","ContactEmail":"hr@dj-invented.com","ApplySubject":"[D&J - {{ho_ten}}]"}]""";
        Check((await extractor.ExtractAsync(new() { Posts = [post] }, new())).Single().ContactEmail == "vuhuyentrang.hr08@gmail.com",
            "Invented address replaced by the one in the post");

        var noEmail = new FacebookRawPost { ExternalId = "noemail", SourceUrl = post.SourceUrl, PostedDate = post.PostedDate,
            Text = "Tuyển phục vụ, liên hệ Zalo 0900000001" };
        bedrock.Output = """[{"Title":"Phục vụ","ContactEmail":"phucvu@gmail.com","ContactPhone":"0900000001"}]""";
        var plain = (await extractor.ExtractAsync(new() { Posts = [noEmail] }, new())).Single();
        Check(plain.ContactEmail is null && plain.ContactPhone == "0900000001", "No address in the post: invented one dropped");

        var twoRoles = new FacebookRawPost { ExternalId = "two", SourceUrl = post.SourceUrl, PostedDate = post.PostedDate,
            Text = "Tuyển bếp và phục vụ. Gửi CV về hr@quan.vn, tiêu đề: Vị trí - Họ tên" };
        bedrock.Output = """
            [{"Title":"Bếp","ContactEmail":"hr@quan.vn","ApplySubject":"Vị trí - Họ tên"},
             {"Title":"Phục vụ","ContactEmail":"HR@quan.vn","ApplySubject":"{{vi_tri}} - {{ho_ten}}"}]
            """;
        var merged = (await extractor.ExtractAsync(new() { Posts = [twoRoles] }, new())).Single();
        Check(merged.ContactEmail == "hr@quan.vn" && merged.ApplySubject == "{{vi_tri}} - {{ho_ten}}",
            "Multiple roles: the shared address and subject survive the merge");
        var disagree = FacebookJobExtractor.ParseListings("""
            [{"Title":"A","ContactEmail":"a@x.vn"},{"Title":"B","ContactEmail":"b@x.vn"}]
            """).Single();
        Check(disagree.ContactEmail is null, "Multiple roles: different addresses are not guessed");

        var entity = new JobPostDto { Title = "x", ContactEmail = "Bad Email", ApplySubject = "a\nb", ApplyNote = new string('n', 2000) }
            .ToEntity(Guid.Empty);
        Check(entity.ContactEmail is null && entity.ApplySubject == "a b" && entity.ApplyNote!.Length == ApplyContact.MaxNoteLength,
            "Saving re-checks the values, whatever the path");
        Check(entity.ToDto().ApplySubject == "a b", "The values reach the API response");
    }
}
