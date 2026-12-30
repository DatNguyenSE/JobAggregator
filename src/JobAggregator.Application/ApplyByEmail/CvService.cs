using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.ApplyByEmail;

public sealed record CvInfo(string FileName, long SizeBytes, DateTime UploadedAt);
public sealed record CvUpload(string UploadUrl, string Key, DateTime ExpiresAt, long MaxBytes, string ContentType);

public enum CvConfirm { Saved, NotConfigured, InvalidKey, NotUploaded, TooLarge, Empty, NotPdf }

/// <summary>
/// One PDF CV per account, at most 5 MB. The browser uploads to a signed URL; the server then checks the object
/// (size, PDF signature) before recording it, and deletes anything that fails the check.
/// </summary>
public interface ICvService
{
    /// <summary>False when no CV storage is configured; nothing can be uploaded then.</summary>
    bool IsConfigured { get; }

    Task<CvInfo?> GetAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>A signed upload URL for a new CV of this account, or null when storage is not configured.</summary>
    CvUpload? CreateUpload(Guid accountId);

    /// <summary>Checks the uploaded object and records it as the account's CV, replacing the previous one.</summary>
    Task<(CvConfirm Result, CvInfo? Cv)> ConfirmAsync(Guid accountId, string? key, string? fileName, CancellationToken ct = default);

    /// <summary>The stored CV bytes and name, for attaching to an email. Null when there is none.</summary>
    Task<(byte[] Bytes, string FileName)?> ReadAsync(Guid accountId, CancellationToken ct = default);
}

/// <inheritdoc cref="ICvService"/>
public sealed class CvService(ICvRepository cvs, ICvStorage storage) : ICvService
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const string PdfContentType = "application/pdf";
    private static readonly TimeSpan UploadWindow = TimeSpan.FromMinutes(10);
    private static readonly Regex KeyShape = new(@"^cvs/[0-9a-f]{32}/[0-9a-f]{32}\.pdf$", RegexOptions.Compiled);

    public bool IsConfigured => storage.IsConfigured;

    public static string KeyPrefix(Guid accountId) => $"cvs/{accountId:N}/";

    /// <summary>Only a key this account could have been given: its own folder, a server-made name.</summary>
    public static bool IsOwnKey(Guid accountId, [NotNullWhen(true)] string? key) =>
        key is not null && KeyShape.IsMatch(key) && key.StartsWith(KeyPrefix(accountId), StringComparison.Ordinal);

    public async Task<CvInfo?> GetAsync(Guid accountId, CancellationToken ct = default) =>
        await cvs.FindAsync(accountId, ct) is { } cv ? new CvInfo(cv.FileName, cv.SizeBytes, cv.UploadedAt) : null;

    public CvUpload? CreateUpload(Guid accountId)
    {
        if (!storage.IsConfigured) return null;
        var key = KeyPrefix(accountId) + Guid.NewGuid().ToString("N") + ".pdf";
        var expiresAt = DateTime.UtcNow.Add(UploadWindow);
        return new CvUpload(storage.CreateUploadUrl(key, expiresAt), key, expiresAt, MaxBytes, PdfContentType);
    }

    public async Task<(CvConfirm Result, CvInfo? Cv)> ConfirmAsync(Guid accountId, string? key, string? fileName,
        CancellationToken ct = default)
    {
        if (!storage.IsConfigured) return (CvConfirm.NotConfigured, null);
        if (!IsOwnKey(accountId, key)) return (CvConfirm.InvalidKey, null);
        var size = await storage.SizeAsync(key, ct);
        if (size is null) return (CvConfirm.NotUploaded, null);
        var problem = size == 0 ? CvConfirm.Empty : size > MaxBytes ? CvConfirm.TooLarge : (CvConfirm?)null;
        if (problem is null)
        {
            var head = await storage.ReadAsync(key, 5, ct);
            if (!IsPdf(head)) problem = CvConfirm.NotPdf;
        }
        if (problem is CvConfirm refused)
        {
            await storage.DeleteAsync(key, ct);
            return (refused, null);
        }

        var name = CleanFileName(fileName);
        var now = DateTime.UtcNow;
        var previous = (await cvs.FindAsync(accountId, ct))?.S3Key;
        await cvs.SaveAsync(new UserCv
        {
            AppUserId = accountId, FileName = name, S3Key = key, SizeBytes = size.Value, UploadedAt = now
        }, ct);
        // The replaced file is no longer needed. A failure here only leaves an orphan object.
        if (previous is not null && previous != key)
        {
            try { await storage.DeleteAsync(previous, ct); } catch (Exception) { /* best effort */ }
        }
        return (CvConfirm.Saved, new CvInfo(name, size.Value, now));
    }

    public async Task<(byte[] Bytes, string FileName)?> ReadAsync(Guid accountId, CancellationToken ct = default)
    {
        var cv = await cvs.FindAsync(accountId, ct);
        if (cv is null || !storage.IsConfigured) return null;
        return (await storage.ReadAsync(cv.S3Key, MaxBytes, ct), cv.FileName);
    }

    public static bool IsPdf(byte[] head) =>
        head.Length >= 5 && head[0] == '%' && head[1] == 'P' && head[2] == 'D' && head[3] == 'F' && head[4] == '-';

    /// <summary>A display name ending in .pdf, without folders or control characters, at most 200 characters.</summary>
    public static string CleanFileName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? "").Replace('\\', '/'));
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0 || name == ".pdf") name = "CV.pdf";
        if (!name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) name += ".pdf";
        return name.Length <= 200 ? name : name[..196] + ".pdf";
    }
}
