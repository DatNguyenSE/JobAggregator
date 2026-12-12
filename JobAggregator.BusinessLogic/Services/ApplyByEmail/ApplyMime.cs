using System.Text;

namespace JobAggregator.BusinessLogic.Services.ApplyByEmail;

/// <summary>The application email as the user confirmed it, plus the CV to attach.</summary>
public sealed record ApplyMail(string FromEmail, string? FromName, string ToEmail, string Subject, string Body,
    byte[] Attachment, string AttachmentName);

/// <summary>
/// Builds the RFC 5322 message Gmail sends: UTF-8 text body and the CV as a PDF attachment. Header values are
/// encoded (RFC 2047 / RFC 2231), so a Vietnamese subject or file name is sent intact and a line break in user
/// text can never start a new header.
/// </summary>
public static class ApplyMime
{
    private const string CrLf = "\r\n";

    public static string Build(ApplyMail mail, string? boundary = null)
    {
        boundary ??= "=_apply_" + Guid.NewGuid().ToString("N");
        var builder = new StringBuilder();
        builder.Append("MIME-Version: 1.0").Append(CrLf);
        builder.Append("From: ").Append(Address(mail.FromName, mail.FromEmail)).Append(CrLf);
        builder.Append("To: ").Append(Address(null, mail.ToEmail)).Append(CrLf);
        builder.Append("Subject: ").Append(EncodeWords(mail.Subject)).Append(CrLf);
        builder.Append("Content-Type: multipart/mixed; boundary=\"").Append(boundary).Append('"').Append(CrLf);
        builder.Append(CrLf);

        builder.Append("--").Append(boundary).Append(CrLf);
        builder.Append("Content-Type: text/plain; charset=UTF-8").Append(CrLf);
        builder.Append("Content-Transfer-Encoding: base64").Append(CrLf).Append(CrLf);
        var body = mail.Body.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", CrLf);
        AppendBase64(builder, Encoding.UTF8.GetBytes(body));

        var name = AttachmentName(mail.AttachmentName);
        builder.Append("--").Append(boundary).Append(CrLf);
        builder.Append("Content-Type: application/pdf; name=\"").Append(Ascii(name)).Append('"').Append(CrLf);
        builder.Append("Content-Disposition: attachment; filename=\"").Append(Ascii(name)).Append("\"; filename*=UTF-8''")
            .Append(Uri.EscapeDataString(name)).Append(CrLf);
        builder.Append("Content-Transfer-Encoding: base64").Append(CrLf).Append(CrLf);
        AppendBase64(builder, mail.Attachment);
        builder.Append("--").Append(boundary).Append("--").Append(CrLf);
        return builder.ToString();
    }

    /// <summary>The message as Gmail's "raw" field: base64url without padding.</summary>
    public static string ToGmailRaw(string message) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(message)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Address(string? name, string email)
    {
        var clean = email.Trim();
        if (clean.Any(c => char.IsControl(c) || c is '<' or '>' or ',' or '"' or ' '))
            throw new ArgumentException("Invalid email address.");
        return string.IsNullOrWhiteSpace(name) ? clean : $"{EncodeWords(name)} <{clean}>";
    }

    /// <summary>
    /// RFC 2047 "B" encoded words, each at most 75 characters, split on whole characters so a Vietnamese letter
    /// is never cut in two.
    /// </summary>
    public static string EncodeWords(string value)
    {
        var text = string.Join(' ', new string(value.Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0) return "";
        if (text.All(c => c is >= ' ' and <= '~') && text.Length <= 60 && !text.Contains("=?")) return text;
        // 39 bytes -> 52 base64 chars -> a 64-character word, so even "Subject: " + word fits in 78 characters.
        const int maxBytes = 39;
        var words = new List<string>();
        var chunk = new StringBuilder();
        var enumerator = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            var element = enumerator.GetTextElement();
            if (chunk.Length > 0 && Encoding.UTF8.GetByteCount(chunk + element) > maxBytes)
            {
                words.Add(Word(chunk.ToString()));
                chunk.Clear();
            }
            chunk.Append(element);
        }
        if (chunk.Length > 0) words.Add(Word(chunk.ToString()));
        return string.Join(CrLf + " ", words);

        static string Word(string part) => "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(part)) + "?=";
    }

    private static string AttachmentName(string name)
    {
        var clean = new string(Path.GetFileName(name ?? "").Select(c => char.IsControl(c) || c is '"' or '\\' or '/' ? '_' : c)
            .ToArray()).Trim();
        if (clean.Length == 0) clean = "CV.pdf";
        return clean.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? clean : clean + ".pdf";
    }

    /// <summary>A plain-ASCII fallback name for mail clients that ignore filename*.</summary>
    private static string Ascii(string name)
    {
        var folded = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            folded.Append(c switch { 'đ' => 'd', 'Đ' => 'D', _ => c is >= ' ' and <= '~' ? c : '_' });
        }
        return folded.ToString();
    }

    private static void AppendBase64(StringBuilder builder, byte[] bytes)
    {
        var encoded = Convert.ToBase64String(bytes);
        for (var offset = 0; offset < encoded.Length; offset += 76)
            builder.Append(encoded, offset, Math.Min(76, encoded.Length - offset)).Append(CrLf);
    }
}
