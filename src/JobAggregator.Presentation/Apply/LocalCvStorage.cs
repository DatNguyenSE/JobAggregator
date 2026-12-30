using JobAggregator.Application.ApplyByEmail;
using JobAggregator.Application.Catalog;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Http;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Storage;

namespace JobAggregator.Presentation.Apply;

/// <summary>
/// Development only, when CV_BUCKET is empty: CVs are kept under temp-storage/ next to the app, like raw scrape
/// data without S3. The "signed URL" points at <see cref="MapLocalCvUpload"/> on this API, so the browser flow
/// (get URL, PUT the file, confirm) is the same as with S3. A deployed Lambda always uses S3.
/// </summary>
internal sealed class LocalCvStorage(IHttpContextAccessor http) : ICvStorage
{
    public const string UploadPath = "/api/account/cv/local-upload";
    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "temp-storage"));

    /// <summary>True on a developer machine that has no CV bucket configured.</summary>
    public static bool IsNeeded(IHostEnvironment environment) =>
        environment.IsDevelopment() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(S3CvStorage.BucketVariable));

    public bool IsConfigured => true;

    public string CreateUploadUrl(string key, DateTime expiresAt)
    {
        var request = http.HttpContext?.Request ?? throw new InvalidOperationException("No request.");
        return $"{request.Scheme}://{request.Host}{request.PathBase}{UploadPath}?key={Uri.EscapeDataString(key)}";
    }

    public Task<long?> SizeAsync(string key, CancellationToken ct)
    {
        var file = new FileInfo(PathOf(key));
        return Task.FromResult(file.Exists ? (long?)file.Length : null);
    }

    public async Task<byte[]> ReadAsync(string key, long maxBytes, CancellationToken ct)
    {
        await using var stream = File.OpenRead(PathOf(key));
        var buffer = new byte[Math.Min(maxBytes, stream.Length)];
        await stream.ReadExactlyAsync(buffer, ct);
        return buffer;
    }

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        File.Delete(PathOf(key));
        return Task.CompletedTask;
    }

    public static async Task WriteAsync(string key, Stream body, long maxBytes, CancellationToken ct)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // One byte over the limit is kept so the confirm step can report "too large" like S3 would.
        var limit = maxBytes + 1;
        await using var file = File.Create(path);
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while (total < limit && (read = await body.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, limit - total)), ct)) > 0)
        {
            await file.WriteAsync(chunk.AsMemory(0, read), ct);
            total += read;
        }
    }

    /// <summary>The file for a key; never outside temp-storage (keys are also checked by shape).</summary>
    private static string PathOf(string key)
    {
        var path = Path.GetFullPath(Path.Combine(Root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid CV key.", nameof(key));
        return path;
    }

    /// <summary>The PUT target of the local "signed URL". The caller may only write into its own folder.</summary>
    public static void MapLocalCvUpload(WebApplication app) =>
        app.MapPut(UploadPath, async (string? key, HttpContext context, IJobUserStatusService users, CancellationToken ct) =>
        {
            if (await users.AccountIdAsync(context.User.Sub(), ct) is not Guid id) return Results.Forbid();
            if (!CvService.IsOwnKey(id, key)) return ApiErrors.Invalid("Khóa tệp không hợp lệ.");
            await WriteAsync(key, context.Request.Body, CvService.MaxBytes, ct);
            return Results.Ok();
        })
            .RequireAuthorization()
            .ExcludeFromDescription();
}
