using System.Text;
using System.Text.RegularExpressions;

namespace JobAggregator.Application.ApplyByEmail;

/// <summary>
/// How to apply to a job, read from a recruitment post: the email that receives CVs, the subject the employer
/// asks for and any other instruction. A future auto-apply step sends CVs to this address, so an address is only
/// kept when it is actually written in the post: the model may not invent one.
/// </summary>
public static class ApplyContact
{
    public const int MaxEmailLength = 254;
    public const int MaxSubjectLength = 300;
    public const int MaxNoteLength = 1000;
    /// <summary>Placeholders a subject may keep; they are filled from the applicant's profile and the job.</summary>
    public const string NamePlaceholder = "{{ho_ten}}";
    public const string PositionPlaceholder = "{{vi_tri}}";

    private static readonly Regex EmailInText = new(
        @"(?<![A-Za-z0-9._%+-])[A-Za-z0-9](?:[A-Za-z0-9._%+-]{0,62}[A-Za-z0-9])?@[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*\.[A-Za-z]{2,24}(?![A-Za-z0-9-])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex WholeEmail = new("^" + EmailInText + "$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Words just before an address that say it is where applications go.
    private static readonly string[] ApplyCues =
    [
        "ứng tuyển", "ung tuyen", "gửi cv", "gui cv", "cv về", "cv ve", "cv qua", "nộp hồ sơ", "nop ho so",
        "hồ sơ về", "ho so ve", "apply", "send cv", "send your cv", "resume", "📩", "✉", "📧"
    ];

    private const RegexOptions Text = RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // While rewriting, the two placeholders are held as these characters so no rule can match inside them.
    // Control characters never survive OneLine, so they cannot come from the post.
    private const char NameMark = '\u0001';
    private const char PositionMark = '\u0002';
    private const string NotWordBefore = @"(?<![\p{L}\p{N}])";
    private const string NotWordAfter = @"(?![\p{L}\p{N}])";
    // Phrases that can only be a placeholder for the applicant's name.
    private static readonly Regex NamePhrase = new(NotWordBefore +
        @"(?:h[ọo]\s*(?:v[àa]|&|\+)?\s*t[êe]n(?:\s+(?:ứng|ung)\s+vi[êe]n)?|t[êe]n\s+(?:ứng|ung)\s+vi[êe]n|t[êe]n\s+c[ủu]a\s+b[ạa]n|full\s*name|your\s+name|candidate\s+name)" +
        NotWordAfter, Text);
    private static readonly Regex PositionPhrase = new(NotWordBefore +
        @"(?:v[ịi]\s*tr[íi]\s+(?:ứng|ung)\s+tuy[ểe]n|t[êe]n\s+v[ịi]\s*tr[íi]|position\s+applied(?:\s+for)?)" +
        NotWordAfter, Text);
    // A bare word stands for a placeholder only when it fills a whole segment, e.g. "[D&J - Tên]" or "Vị trí - Tên".
    private const string Edge = @"[\[\](){}<>|/:,;\-–—+\u0001\u0002]";
    private static readonly Regex NameSegment = new(
        $@"(?<=(?:^|{Edge})\s*)(?:t[êe]n|name)(?=\s*(?:$|{Edge}))", Text);
    private static readonly Regex PositionSegment = new(
        $@"(?<=(?:^|{Edge})\s*)(?:v[ịi]\s*tr[íi]|position|job\s*title)(?=\s*(?:$|{Edge}))", Text);
    private static readonly Regex AnyPlaceholder = new(@"\{\{\s*([^{}]*?)\s*\}\}", RegexOptions.Compiled);
    // "<{{ho_ten}}>" or "{Họ tên}" around a placeholder add nothing.
    private static readonly Regex WrappedMark = new(@"[<{]\s*([\u0001\u0002])\s*[>}]", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    /// <summary>A valid, lower-case address, or null.</summary>
    public static string? NormalizeEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var email = value.Trim().Trim('<', '>', '(', ')', '[', ']', '"', '\'', '.', ',', ';', ':');
        if (email.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) email = email[7..];
        email = email.ToLowerInvariant();
        if (email.Length > MaxEmailLength || !WholeEmail.IsMatch(email)) return null;
        var local = email[..email.IndexOf('@')];
        return local.Length > 64 || local.Contains("..") ? null : email;
    }

    /// <summary>Every distinct address written in the text, in order of appearance.</summary>
    public static IReadOnlyList<string> FindEmails(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        return EmailInText.Matches(text).Select(match => NormalizeEmail(match.Value)).OfType<string>().Distinct().ToList();
    }

    /// <summary>
    /// The address to store. The model's answer is kept only when the post's text contains it, or, for a post read
    /// from its images, when the text has no address at all. Otherwise an address from the text wins, preferring one
    /// that follows an "ứng tuyển / gửi CV" cue.
    /// </summary>
    public static string? ResolveEmail(string? modelEmail, string? postText, bool readFromImages)
    {
        var inText = FindEmails(postText);
        var answer = NormalizeEmail(modelEmail);
        if (answer != null && inText.Contains(answer)) return answer;
        if (inText.Count == 0) return answer != null && readFromImages ? answer : null;
        return PreferredEmail(inText, postText!);
    }

    private static string PreferredEmail(IReadOnlyList<string> emails, string text)
    {
        var lower = text.ToLowerInvariant();
        foreach (var email in emails)
        {
            var at = lower.IndexOf(email, StringComparison.Ordinal);
            if (at < 0) continue;
            var before = lower[Math.Max(0, at - 60)..at];
            if (ApplyCues.Any(cue => before.Contains(cue, StringComparison.Ordinal))) return email;
        }
        return emails[0];
    }

    /// <summary>
    /// The subject as one line, with the applicant's name written as {{ho_ten}} and the position as {{vi_tri}}.
    /// Any other {{...}} loses its braces. Null when empty or too long to be a subject.
    /// </summary>
    public static string? NormalizeSubject(string? value)
    {
        var subject = OneLine(value);
        if (subject is null) return null;
        subject = subject.Trim('"', '\'', '“', '”', '‘', '’').Trim();
        // Keep the two known placeholders; anything else in braces is plain text.
        subject = AnyPlaceholder.Replace(subject, match => match.Groups[1].Value.ToLowerInvariant() switch
        {
            "ho_ten" => NameMark.ToString(),
            "vi_tri" => PositionMark.ToString(),
            _ => match.Groups[1].Value
        });
        subject = PositionPhrase.Replace(subject, PositionMark.ToString());
        subject = NamePhrase.Replace(subject, NameMark.ToString());
        subject = PositionSegment.Replace(subject, PositionMark.ToString());
        subject = NameSegment.Replace(subject, NameMark.ToString());
        subject = WrappedMark.Replace(subject, "$1").Trim()
            .Replace(NameMark.ToString(), NamePlaceholder).Replace(PositionMark.ToString(), PositionPlaceholder);
        return subject.Length is 0 or > MaxSubjectLength ? null : subject;
    }

    /// <summary>Other instructions as one line, cut to <see cref="MaxNoteLength"/>.</summary>
    public static string? NormalizeNote(string? value)
    {
        var note = OneLine(value);
        if (note is null) return null;
        return note.Length <= MaxNoteLength ? note : note[..MaxNoteLength].TrimEnd();
    }

    // No line breaks or control characters: a subject becomes an email header later.
    private static string? OneLine(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = new string(value.Normalize(NormalizationForm.FormC)
            .Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        text = Spaces.Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }
}
