using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using JobAggregator.Application.ApplyByEmail;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Google;

/// <summary>
/// Apply by email: template rendering, the MIME message, CV checks, the Gmail connection and sending. Google, Gmail
/// and S3 are faked; no network call is made. Needs the isolated PostgreSQL on port 55439. Run with --apply-email.
/// </summary>
static class ApplyEmailChecks
{
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }

    public static async Task RunAsync()
    {
        Rendering();
        Mime();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=55439;Database=postgres;Username=catalog_test").Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await Flow(db);
        await tx.RollbackAsync();
        Console.WriteLine($"PASS: {checks} apply by email checks. Test rows rolled back.");
    }

    static void Rendering()
    {
        var values = new ApplyValues("Nguyễn Văn A", "D&J", "IT Support & POS");
        var subject = ApplyTemplateRenderer.Render("[D&J - {{ho_ten}}]", values);
        Check(subject.Text == "[D&J - Nguyễn Văn A]" && subject.Missing.Count == 0, "Render: the sample subject gets the name");
        var body = ApplyTemplateRenderer.Render("Kính gửi {{ ten_cong_ty }},\nTôi là {{HO_TEN}}, ứng tuyển {{vi_tri}}.", values);
        Check(body.Text == "Kính gửi D&J,\nTôi là Nguyễn Văn A, ứng tuyển IT Support & POS.", "Render: spacing and case of variables");
        var gaps = ApplyTemplateRenderer.Render("{{ten_cong_ty}} - {{ho_ten}}", new ApplyValues(null, " ", "x"));
        Check(gaps.Text == " - " && gaps.Missing.SequenceEqual(["ten_cong_ty", "ho_ten"]), "Render: empty values reported as missing");
        Check(ApplyTemplateRenderer.Render("{{luong}} {{ x }}", values).Text == "{{luong}} {{ x }}", "Render: unknown variables left as typed");
        Check(ApplyTemplateRenderer.HasVariables("Còn {{ho_ten}}") && !ApplyTemplateRenderer.HasVariables("{{luong}}"),
            "Render: only known variables count as unfilled");
    }

    static void Mime()
    {
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n" + new string('x', 300));
        var mail = new ApplyMail("me@gmail.com", "Nguyễn Văn A", "hr@dj.vn", "[D&J - Nguyễn Văn A]\r\nBcc: evil@x.com",
            "Kính gửi D&J,\nTôi là A.", pdf, "CV Nguyễn Văn A.pdf");
        var message = ApplyMime.Build(mail, "BOUNDARY");
        var headers = message[..message.IndexOf("\r\n\r\n", StringComparison.Ordinal)];
        Check(!headers.Split("\r\n").Any(line => line.StartsWith("Bcc:", StringComparison.OrdinalIgnoreCase)),
            "MIME: a line break in the subject cannot add a header");
        var subjectLines = headers.Split("\r\n").SkipWhile(l => !l.StartsWith("Subject:")).TakeWhile((l, i) => i == 0 || l.StartsWith(' '));
        var decoded = string.Concat(subjectLines.Select(l => l.Replace("Subject: ", "").Trim())
            .SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(word => Encoding.UTF8.GetString(Convert.FromBase64String(word[10..^2]))));
        Check(decoded == "[D&J - Nguyễn Văn A] Bcc: evil@x.com", "MIME: Vietnamese subject encoded and decodes intact");
        Check(subjectLines.All(l => l.Length <= 78), "MIME: header lines stay within 78 characters");
        Check(headers.Contains("From: =?UTF-8?B?") && headers.Contains("<me@gmail.com>") && headers.Contains("To: hr@dj.vn"),
            "MIME: From with encoded name, To as given");
        Check(message.Contains("filename*=UTF-8''CV%20Nguy%E1%BB%85n%20V%C4%83n%20A.pdf") &&
              message.Contains("filename=\"CV Nguyen Van A.pdf\""), "MIME: attachment name in UTF-8 with an ASCII fallback");
        var parts = message.Split("--BOUNDARY");
        var attachment = parts[2][(parts[2].IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..].Trim();
        Check(attachment.Split("\r\n").All(l => l.Length <= 76) &&
              Convert.FromBase64String(attachment.Replace("\r\n", "")).SequenceEqual(pdf), "MIME: CV attached byte for byte");
        var text = parts[1][(parts[1].IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..].Trim();
        Check(Encoding.UTF8.GetString(Convert.FromBase64String(text.Replace("\r\n", ""))) == "Kính gửi D&J,\r\nTôi là A.",
            "MIME: body in UTF-8 with CRLF line ends");
        var raw = ApplyMime.ToGmailRaw(message);
        Check(!raw.Contains('+') && !raw.Contains('/') && !raw.Contains('='), "MIME: Gmail raw is base64url without padding");
        var threw = false;
        try { ApplyMime.Build(mail with { ToEmail = "a@x.vn, b@y.vn" }); } catch (ArgumentException) { threw = true; }
        Check(threw, "MIME: a second recipient cannot be smuggled into To");
    }

    static async Task Flow(AppDbContext db)
    {
        var now = DateTime.UtcNow;
        var user = new AppUser { Id = Guid.NewGuid(), CognitoSub = Guid.NewGuid().ToString(), DisplayName = "Tên Cognito" };
        var other = new AppUser { Id = Guid.NewGuid(), CognitoSub = Guid.NewGuid().ToString() };
        db.AppUsers.AddRange(user, other);
        var keyword = new SearchKeyword { Id = Guid.NewGuid(), Keyword = "apply-" + Guid.NewGuid() };
        db.SearchKeywords.Add(keyword);
        var job = new JobPost
        {
            Id = Guid.NewGuid(), Platform = "facebook", ExternalId = "apply_" + Guid.NewGuid(), SourceUrl = "https://facebook.com/x",
            SearchKeywordId = keyword.Id, Title = "IT Support", EmployerName = "D&J", PostedDate = now, CreatedAt = now,
            ContactEmail = "vuhuyentrang.hr08@gmail.com", ApplySubject = "[D&J - {{ho_ten}}]"
        };
        db.JobPosts.Add(job);
        await db.SaveChangesAsync();

        var storage = new FakeStorage();
        var accounts = new JobAggregator.Infrastructure.Persistence.Repositories.AccountRepository(db);
        var cvs = new CvService(new JobAggregator.Infrastructure.Persistence.Repositories.CvRepository(db), storage);
        // CV checks
        var upload = cvs.CreateUpload(user.Id)!;
        Check(upload.Key.StartsWith(CvService.KeyPrefix(user.Id)) && upload.MaxBytes == 5 * 1024 * 1024 &&
              upload.ExpiresAt <= now.AddMinutes(11), "CV: upload key in the account's folder, 5 MB, 10 minutes");
        var foreign = cvs.CreateUpload(other.Id)!.Key;
        storage.Objects[foreign] = Pdf(100);
        Check((await cvs.ConfirmAsync(user.Id, foreign, "x.pdf")).Result == CvConfirm.InvalidKey, "CV: another account's key refused");
        Check((await cvs.ConfirmAsync(user.Id, "cvs/../secret.pdf", "x.pdf")).Result == CvConfirm.InvalidKey, "CV: a made-up key refused");
        Check((await cvs.ConfirmAsync(user.Id, upload.Key, "x.pdf")).Result == CvConfirm.NotUploaded, "CV: nothing uploaded yet");
        storage.Objects[upload.Key] = Encoding.ASCII.GetBytes("MZ not a pdf");
        Check((await cvs.ConfirmAsync(user.Id, upload.Key, "x.pdf")).Result == CvConfirm.NotPdf && !storage.Objects.ContainsKey(upload.Key),
            "CV: a file that is not a PDF is refused and deleted");
        var big = cvs.CreateUpload(user.Id)!.Key;
        storage.Objects[big] = Pdf((int)CvService.MaxBytes + 1);
        Check((await cvs.ConfirmAsync(user.Id, big, "x.pdf")).Result == CvConfirm.TooLarge && !storage.Objects.ContainsKey(big),
            "CV: over 5 MB is refused and deleted");
        var first = cvs.CreateUpload(user.Id)!.Key;
        storage.Objects[first] = Pdf(2000);
        var saved = await cvs.ConfirmAsync(user.Id, first, @"C:\Users\a\CV Nguyễn Văn A");
        Check(saved.Result == CvConfirm.Saved && saved.Cv!.FileName == "CV Nguyễn Văn A.pdf" && saved.Cv.SizeBytes == 2000,
            "CV: a PDF is saved with a clean name");
        var second = cvs.CreateUpload(user.Id)!.Key;
        storage.Objects[second] = Pdf(3000);
        await cvs.ConfirmAsync(user.Id, second, "CV mới.pdf");
        Check(!storage.Objects.ContainsKey(first) && (await cvs.GetAsync(user.Id))!.FileName == "CV mới.pdf" &&
              await db.UserCvs.CountAsync(c => c.AppUserId == user.Id) == 1, "CV: uploading again replaces the old file");

        // Gmail connection
        var google = new FakeGoogle();
        var oauth = new GoogleOAuthClient(new HttpClient(google), new GmailOptions
            { ClientId = "client", ClientSecret = "secret", RedirectUri = "https://api.example/api/account/gmail/callback" });
        var protector = new FakeProtector();
        var gmail = new GmailConnectionService(new JobAggregator.Infrastructure.Persistence.Repositories.GmailConnectionRepository(db),
            accounts, new EfUnitOfWork(db), oauth, protector);
        Check(!(await gmail.StatusAsync(user.Id)).Connected, "Gmail: not connected at first");
        var url = new Uri((await gmail.StartAsync(user.Id))!);
        var query = HttpUtility.ParseQueryString(url.Query);
        var state = query["state"]!;
        Check(url.Host == "accounts.google.com" && query["scope"]!.Contains(GoogleOAuthClient.SendScope) &&
              !query["scope"]!.Contains("gmail.readonly") && query["access_type"] == "offline" &&
              query["code_challenge_method"] == "S256" && state.Length >= 43, "Gmail: consent URL asks only to send, with PKCE");
        Check(await gmail.CompleteAsync("forged", "code", null) == GmailConnectResult.InvalidState, "Gmail: unknown state refused");
        Check(await gmail.CompleteAsync(state, null, "access_denied") == GmailConnectResult.Denied, "Gmail: user declined");
        Check(await gmail.CompleteAsync(state, "code", null) == GmailConnectResult.InvalidState, "Gmail: state works only once");
        var expired = HttpUtility.ParseQueryString(new Uri((await gmail.StartAsync(user.Id))!).Query)["state"]!;
        await db.GmailOAuthStates.Where(s => s.State == expired).ExecuteUpdateAsync(u => u.SetProperty(s => s.ExpiresAt, now.AddMinutes(-1)));
        // Each request has its own context in the app; here the shared one must forget the row it just added.
        db.ChangeTracker.Clear();
        Check(await gmail.CompleteAsync(expired, "code", null) == GmailConnectResult.InvalidState, "Gmail: expired state refused");

        google.Scope = "openid email";
        var noScope = HttpUtility.ParseQueryString(new Uri((await gmail.StartAsync(user.Id))!).Query)["state"]!;
        Check(await gmail.CompleteAsync(noScope, "code", null) == GmailConnectResult.ScopeMissing && google.Revoked == 1,
            "Gmail: unticked send permission is refused and handed back");
        google.Scope = "openid email " + GoogleOAuthClient.SendScope;
        var good = HttpUtility.ParseQueryString(new Uri((await gmail.StartAsync(user.Id))!).Query)["state"]!;
        Check(await gmail.CompleteAsync(good, "code", null) == GmailConnectResult.Connected, "Gmail: connected");
        Check(google.LastVerifier is { Length: >= 43 } && google.LastRedirect == "https://api.example/api/account/gmail/callback",
            "Gmail: code exchanged with the PKCE verifier and fixed redirect");
        var row = await db.UserGmailConnections.AsNoTracking().SingleAsync(r => r.AppUserId == user.Id);
        Check(row.GoogleEmail == "me@gmail.com" && row.EncryptedRefreshToken != "refresh-1" && !row.EncryptedRefreshToken.Contains("refresh-1"),
            "Gmail: only the encrypted refresh token is stored");
        var status = await gmail.StatusAsync(user.Id);
        Check(status.Connected && status.Email == "me@gmail.com" && !status.NeedsReconnect, "Gmail: status shows the address");

        // Preview and send
        var sender = new FakeSender();
        var statuses = CatalogServices.Statuses(db);
        var templates = new JobAggregator.Infrastructure.Persistence.Repositories.ApplyTemplateRepository(db);
        var apply = new ApplyEmailService(new JobAggregator.Infrastructure.Persistence.Repositories.JobPostRepository(db), accounts,
            templates, new JobAggregator.Infrastructure.Persistence.Repositories.ApplicationEmailRepository(db), new EfUnitOfWork(db),
            cvs, gmail, sender, statuses);
        var preview = (await apply.PreviewAsync(user.CognitoSub, job.Id))!;
        Check(preview.Missing.SequenceEqual([ApplyEmailService.Need.Template]) && preview.Subject == "[D&J - Tên Cognito]",
            "Preview: name falls back to the account name; only the template is missing");
        await new ApplyTemplateService(templates).SaveAsync(user.Id, "Kính gửi {{ten_cong_ty}},\nTôi là {{ho_ten}}, ứng tuyển {{vi_tri}}.");
        db.UserProfiles.Add(new UserProfile { AppUserId = user.Id, FullName = "Nguyễn Văn A", CreatedAt = now, UpdatedAt = now });
        await db.SaveChangesAsync();
        preview = (await apply.PreviewAsync(user.CognitoSub, job.Id))!;
        Check(preview.Missing.Count == 0 && preview.From == "me@gmail.com" && preview.To == "vuhuyentrang.hr08@gmail.com" &&
              preview.Subject == "[D&J - Nguyễn Văn A]" && preview.Body == "Kính gửi D&J,\nTôi là Nguyễn Văn A, ứng tuyển IT Support." &&
              preview.CvFileName == "CV mới.pdf" && preview.SentToday == 0 && preview.DailyLimit == 20,
            "Preview: the sample post renders the employer's subject, the letter and the CV");
        Check(await apply.PreviewAsync(user.CognitoSub, Guid.NewGuid()) is null && await apply.PreviewAsync("", job.Id) is null,
            "Preview: unknown job or identity gives nothing");
        var otherPreview = (await apply.PreviewAsync(other.CognitoSub, job.Id))!;
        Check(otherPreview.From is null && otherPreview.Missing.Contains(ApplyEmailService.Need.Gmail) &&
              otherPreview.Missing.Contains(ApplyEmailService.Need.Cv), "Preview: another account sees only its own settings");

        var bad = await apply.SendAsync(user.CognitoSub, job.Id, new ApplySendInput("a@x.vn, b@y.vn", "", "{{ho_ten}}"));
        Check(bad.Status == ApplySendStatus.Invalid && bad.Errors!.Keys.ToHashSet().SetEquals(["to", "subject", "body"]) && sender.Sent.Count == 0,
            "Send: two recipients, empty subject and an unfilled body are refused");
        var edited = new ApplySendInput(" HR@dj.vn ", "[D&J - Nguyễn Văn A]\nBcc: x@y.z", "Nội dung đã sửa.");
        var sent = await apply.SendAsync(user.CognitoSub, job.Id, edited);
        Check(sent.Status == ApplySendStatus.Sent && sent.MessageId == "gmail-1", "Send: sent through Gmail");
        var mail = sender.Sent.Single();
        Check(mail.ToEmail == "hr@dj.vn" && mail.Subject == "[D&J - Nguyễn Văn A] Bcc: x@y.z" && mail.Body == "Nội dung đã sửa." &&
              mail.FromEmail == "me@gmail.com" && mail.FromName == "Nguyễn Văn A" && mail.AttachmentName == "CV mới.pdf" &&
              CvService.IsPdf(mail.Attachment) && sender.Tokens.Single() == "access-1", "Send: exactly the edited text, from the user's Gmail, with the CV");
        Check((await db.UserJobStatuses.SingleAsync(s => s.AppUserId == user.Id && s.JobPostId == job.Id)).Status == "applied",
            "Send: the job is marked applied");
        var record = await db.ApplicationEmails.SingleAsync(m => m.AppUserId == user.Id);
        Check(record.Status == ApplicationEmail.Sent && record.ToEmail == "hr@dj.vn" && record.GmailMessageId == "gmail-1",
            "Send: recorded for the daily limit");
        Check((await apply.SendAsync(other.CognitoSub, job.Id, edited)).Status == ApplySendStatus.NotReady,
            "Send: an account without CV or Gmail cannot send");

        for (var i = 1; i < ApplyEmailService.DailyLimit; i++)
            db.ApplicationEmails.Add(new ApplicationEmail { Id = Guid.NewGuid(), AppUserId = user.Id, JobPostId = job.Id,
                ToEmail = "hr@dj.vn", Subject = "s", Status = ApplicationEmail.Sent, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        Check((await apply.SendAsync(user.CognitoSub, job.Id, edited)).Status == ApplySendStatus.DailyLimit && sender.Sent.Count == 1,
            "Send: 20 a day at most");
        await db.ApplicationEmails.Where(m => m.AppUserId == user.Id).ExecuteUpdateAsync(u => u.SetProperty(m => m.CreatedAt, now.AddDays(-2)));

        sender.Revoke = true;
        Check((await apply.SendAsync(user.CognitoSub, job.Id, edited)).Status == ApplySendStatus.Reconnect &&
              (await gmail.StatusAsync(user.Id)).NeedsReconnect, "Send: Gmail refusing the token asks to reconnect");
        Check((await apply.PreviewAsync(user.CognitoSub, job.Id))!.Missing.Contains(ApplyEmailService.Need.GmailReconnect),
            "Preview: shows that Gmail needs reconnecting");
        await db.UserGmailConnections.Where(r => r.AppUserId == user.Id).ExecuteUpdateAsync(u => u.SetProperty(r => r.NeedsReconnect, false));
        google.RefreshFails = true;
        Check(await gmail.AccessAsync(user.Id) is null && (await gmail.StatusAsync(user.Id)).NeedsReconnect,
            "Gmail: a revoked refresh token marks the connection for reconnect");

        var revokedBefore = google.Revoked;
        await gmail.DisconnectAsync(user.Id);
        Check(!(await gmail.StatusAsync(user.Id)).Connected && google.Revoked == revokedBefore + 1 && google.LastRevoked == "refresh-1",
            "Gmail: disconnect removes the token and revokes it at Google");

        db.JobPosts.Remove(job);
        await db.SaveChangesAsync();
        Check(await db.ApplicationEmails.CountAsync(m => m.AppUserId == user.Id && m.JobPostId == null) == ApplyEmailService.DailyLimit,
            "Deleting the job keeps the send records");
    }

    static byte[] Pdf(int size)
    {
        var bytes = new byte[size];
        Encoding.ASCII.GetBytes("%PDF-").CopyTo(bytes, 0);
        return bytes;
    }

    sealed class FakeStorage : ICvStorage
    {
        public readonly Dictionary<string, byte[]> Objects = new();
        public bool IsConfigured => true;
        public string CreateUploadUrl(string key, DateTime expiresAt) => "https://s3.example/" + key;
        public Task<long?> SizeAsync(string key, CancellationToken ct) =>
            Task.FromResult(Objects.TryGetValue(key, out var bytes) ? (long?)bytes.Length : null);
        public Task<byte[]> ReadAsync(string key, long maxBytes, CancellationToken ct) =>
            Task.FromResult(Objects[key].Take((int)maxBytes).ToArray());
        public Task DeleteAsync(string key, CancellationToken ct) { Objects.Remove(key); return Task.CompletedTask; }
    }

    sealed class FakeProtector : ITokenProtector
    {
        public bool IsConfigured => true;
        public Task<string> ProtectAsync(string token, Guid accountId, CancellationToken ct) =>
            Task.FromResult("enc:" + accountId + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(token)));
        public Task<string> UnprotectAsync(string value, Guid accountId, CancellationToken ct)
        {
            var prefix = "enc:" + accountId + ":";
            if (!value.StartsWith(prefix)) throw new InvalidOperationException("Wrong account");
            return Task.FromResult(Encoding.UTF8.GetString(Convert.FromBase64String(value[prefix.Length..])));
        }
    }

    sealed class FakeSender : IApplyMailSender
    {
        public readonly List<ApplyMail> Sent = new();
        public readonly List<string> Tokens = new();
        public bool Revoke;
        public Task<string> SendAsync(string accessToken, ApplyMail mail, CancellationToken ct)
        {
            if (Revoke) throw new GoogleGrantRevokedException();
            Sent.Add(mail); Tokens.Add(accessToken);
            return Task.FromResult("gmail-" + Sent.Count);
        }
    }

    /// <summary>Google's token and revoke endpoints.</summary>
    sealed class FakeGoogle : HttpMessageHandler
    {
        public string Scope = "openid email " + GoogleOAuthClient.SendScope;
        public bool RefreshFails;
        public int Revoked;
        public string? LastRevoked, LastVerifier, LastRedirect;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(ct));
            if (request.RequestUri!.AbsoluteUri == "https://oauth2.googleapis.com/revoke")
            {
                Revoked++; LastRevoked = form["token"];
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            if (request.RequestUri.AbsoluteUri != "https://oauth2.googleapis.com/token" || form["client_secret"] != "secret")
                throw new Exception("Unexpected Google call");
            if (form["grant_type"] == "authorization_code")
            {
                LastVerifier = form["code_verifier"]; LastRedirect = form["redirect_uri"];
                var claims = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"email\":\"Me@Gmail.com\",\"email_verified\":true}"))
                    .TrimEnd('=').Replace('+', '-').Replace('/', '_');
                return Json(new { access_token = "access-0", refresh_token = "refresh-1", scope = Scope, id_token = $"h.{claims}.s" });
            }
            if (RefreshFails || form["refresh_token"] != "refresh-1")
                return Json(new { error = "invalid_grant" }, HttpStatusCode.BadRequest);
            return Json(new { access_token = "access-1" });
        }

        static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
    }
}
