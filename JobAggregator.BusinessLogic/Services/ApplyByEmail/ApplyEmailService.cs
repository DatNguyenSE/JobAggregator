using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.BusinessLogic.Services.ApplyByEmail;

/// <summary>What the compose window opens with. Every field is editable before sending.</summary>
public sealed record ApplyPreview(string? From, string? To, string Subject, string Body, string? CvFileName,
    long? CvSizeBytes, IReadOnlyList<string> Missing, int SentToday, int DailyLimit);

public sealed record ApplySendInput(string? To, string? Subject, string? Body);

public enum ApplySendStatus { Sent, Invalid, JobNotFound, AccountInactive, NotReady, DailyLimit, Reconnect, Failed }

public sealed record ApplySendResult(ApplySendStatus Status, string? MessageId = null,
    IReadOnlyDictionary<string, string[]>? Errors = null, IReadOnlyList<string>? Missing = null);

/// <summary>
/// Prepares and sends an application from the user's own Gmail: the employer's address and required subject,
/// the user's cover letter with the job filled in, and the stored CV. Nothing is sent without the user pressing
/// "Gửi" on the exact text shown; the server sends that text after re-checking it.
/// </summary>
public sealed class ApplyEmailService(AppDbContext db, CvService cvs, GmailConnectionService gmail,
    IApplyMailSender sender, JobUserStatusService statuses)
{
    public const int DailyLimit = 20;
    public const int MaxBodyLength = 20000;
    /// <summary>Codes in <see cref="ApplyPreview.Missing"/>, each pointing the user to one setting.</summary>
    public static class Need
    {
        public const string FullName = "full_name";
        public const string Cv = "cv";
        public const string Template = "template";
        public const string Gmail = "gmail";
        public const string GmailReconnect = "gmail_reconnect";
        public const string ContactEmail = "contact_email";
        public const string NotConfigured = "not_configured";
    }

    private sealed record Context(Guid AccountId, string? FullName, CvInfo? Cv, string? Template, GmailStatus Gmail);

    public async Task<ApplyPreview?> PreviewAsync(string ownerSub, Guid jobId, CancellationToken ct = default)
    {
        var accountId = await statuses.AccountIdAsync(ownerSub, ct);
        if (accountId is not Guid id) return null;
        var job = await db.JobPosts.AsNoTracking().Where(j => j.Id == jobId)
            .Select(j => new { j.ContactEmail, j.ApplySubject, j.EmployerName, j.Title }).SingleOrDefaultAsync(ct);
        if (job is null) return null;
        var context = await ContextAsync(id, ct);
        var values = new ApplyValues(context.FullName, job.EmployerName, job.Title);
        var subject = ApplyTemplateRenderer.Render(job.ApplySubject ?? DefaultSubject, values);
        var body = ApplyTemplateRenderer.Render(context.Template ?? "", values);
        var missing = Missing(context, job.ContactEmail);
        // A variable with no value (e.g. the post names no company) is left for the user to type in.
        foreach (var name in subject.Missing.Concat(body.Missing).Distinct())
            if (name == ApplyTemplateRenderer.Name && !missing.Contains(Need.FullName)) missing.Add(Need.FullName);
        return new ApplyPreview(context.Gmail.Email, job.ContactEmail, subject.Text, body.Text, context.Cv?.FileName,
            context.Cv?.SizeBytes, missing, await SentTodayAsync(id, ct), DailyLimit);
    }

    public async Task<ApplySendResult> SendAsync(string ownerSub, Guid jobId, ApplySendInput input, CancellationToken ct = default)
    {
        var accountId = await statuses.AccountIdAsync(ownerSub, ct);
        if (accountId is not Guid id) return new(ApplySendStatus.AccountInactive);
        if (!await db.JobPosts.AnyAsync(j => j.Id == jobId, ct)) return new(ApplySendStatus.JobNotFound);

        var errors = new Dictionary<string, string[]>();
        var to = ApplyContact.NormalizeEmail(input.To);
        if (to is null) errors["to"] = ["Nhập một địa chỉ email hợp lệ."];
        var subject = CleanSubject(input.Subject);
        if (subject is null) errors["subject"] = ["Nhập tiêu đề email (tối đa 300 ký tự)."];
        else if (ApplyTemplateRenderer.HasVariables(subject)) errors["subject"] = ["Tiêu đề còn chỗ trống chưa điền."];
        var body = (input.Body ?? "").Replace("\0", "").Trim();
        if (body.Length == 0) errors["body"] = ["Nhập nội dung thư."];
        else if (body.Length > MaxBodyLength) errors["body"] = [$"Nội dung tối đa {MaxBodyLength} ký tự."];
        else if (ApplyTemplateRenderer.HasVariables(body)) errors["body"] = ["Nội dung còn chỗ trống chưa điền."];
        if (errors.Count > 0) return new(ApplySendStatus.Invalid, Errors: errors);

        var context = await ContextAsync(id, ct);
        // The employer's address may be edited, so only what the user can fix here blocks the send.
        var missing = Missing(context, contactEmail: to).Where(need => need != Need.Template).ToList();
        if (missing.Count > 0) return new(ApplySendStatus.NotReady, Missing: missing);
        if (await SentTodayAsync(id, ct) >= DailyLimit) return new(ApplySendStatus.DailyLimit);

        var access = await gmail.AccessAsync(id, ct);
        if (access is null) return new(ApplySendStatus.Reconnect, Missing: [Need.GmailReconnect]);
        var cv = await cvs.ReadAsync(id, ct);
        if (cv is null) return new(ApplySendStatus.NotReady, Missing: [Need.Cv]);

        var mail = new ApplyMail(access.Value.Email, context.FullName, to!, subject!, body, cv.Value.Bytes, cv.Value.FileName);
        string messageId;
        try { messageId = await sender.SendAsync(access.Value.AccessToken, mail, ct); }
        catch (GoogleGrantRevokedException)
        {
            await gmail.MarkReconnectAsync(id, ct);
            return new(ApplySendStatus.Reconnect, Missing: [Need.GmailReconnect]);
        }
        catch (HttpRequestException)
        {
            await RecordAsync(id, jobId, to!, subject!, null, ApplicationEmail.Failed, ct);
            return new(ApplySendStatus.Failed);
        }
        await RecordAsync(id, jobId, to!, subject!, messageId, ApplicationEmail.Sent, ct);
        await statuses.SetAsync(ownerSub, jobId, UserJobStatus.Applied, ct);
        return new(ApplySendStatus.Sent, messageId);
    }

    private const string DefaultSubject = "Ứng tuyển {{vi_tri}} - {{ho_ten}}";

    private async Task<Context> ContextAsync(Guid accountId, CancellationToken ct)
    {
        var name = await db.UserProfiles.AsNoTracking().Where(p => p.AppUserId == accountId)
            .Select(p => p.FullName).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(name))
            name = await db.AppUsers.AsNoTracking().Where(u => u.Id == accountId).Select(u => u.DisplayName).SingleOrDefaultAsync(ct);
        var template = await db.UserApplyTemplates.AsNoTracking().Where(t => t.AppUserId == accountId)
            .Select(t => t.Body).SingleOrDefaultAsync(ct);
        return new Context(accountId, string.IsNullOrWhiteSpace(name) ? null : name.Trim(), await cvs.GetAsync(accountId, ct),
            string.IsNullOrWhiteSpace(template) ? null : template, await gmail.StatusAsync(accountId, ct));
    }

    private List<string> Missing(Context context, string? contactEmail)
    {
        var missing = new List<string>();
        if (!gmail.IsConfigured || !cvs.IsConfigured) missing.Add(Need.NotConfigured);
        if (contactEmail is null) missing.Add(Need.ContactEmail);
        if (context.FullName is null) missing.Add(Need.FullName);
        if (context.Cv is null) missing.Add(Need.Cv);
        if (context.Template is null) missing.Add(Need.Template);
        if (!context.Gmail.Connected) missing.Add(Need.Gmail);
        else if (context.Gmail.NeedsReconnect) missing.Add(Need.GmailReconnect);
        return missing;
    }

    /// <summary>Sent today, Vietnam time (UTC+7, no daylight saving).</summary>
    private Task<int> SentTodayAsync(Guid accountId, CancellationToken ct)
    {
        var offset = TimeSpan.FromHours(7);
        var start = DateTime.SpecifyKind((DateTime.UtcNow + offset).Date - offset, DateTimeKind.Utc);
        return db.ApplicationEmails.CountAsync(m => m.AppUserId == accountId && m.Status == ApplicationEmail.Sent &&
            m.CreatedAt >= start, ct);
    }

    private async Task RecordAsync(Guid accountId, Guid jobId, string to, string subject, string? messageId, string status,
        CancellationToken ct)
    {
        db.ApplicationEmails.Add(new ApplicationEmail
        {
            Id = Guid.NewGuid(), AppUserId = accountId, JobPostId = jobId, ToEmail = to, Subject = subject,
            GmailMessageId = messageId, Status = status, CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The user's subject as one line; null when empty or longer than 300 characters.</summary>
    public static string? CleanSubject(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var line = string.Join(' ', new string(value.Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Length is 0 or > ApplyContact.MaxSubjectLength ? null : line;
    }
}
