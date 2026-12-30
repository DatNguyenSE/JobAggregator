using JobAggregator.Application.Abstractions;
using System.Text.RegularExpressions;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Infrastructure.Storage;

/// <summary>
/// Raw scrape data and the staged post images of a run.
/// With a bucket (RAW_DATA_BUCKET, always set on AWS) everything is in S3 and a storage error reaches the caller, so
/// the run is marked failed or the queue retries the message. Without a bucket (a developer machine) the files are
/// kept under temp-storage/ next to the app. The mode is fixed by configuration: an S3 error never falls back to
/// the local disk, where the next step of a deployed run could not find the data.
/// </summary>
public sealed class S3StorageService : IRawDataStorage
{
    public const string BucketVariable = "RAW_DATA_BUCKET";

    // Raw data of every source is stored under this prefix; the name predates the second source and existing runs keep their keys.
    private const string RawJsonPrefix = "raw-jobs/facebook/";
    private const string LocalRoot = "temp-storage";

    private static readonly Regex ImageKey = new("^raw-images/[0-9a-f]{32}/[0-9a-f]{32}\\.jpg$", RegexOptions.Compiled);

    private readonly IAmazonS3 _s3;
    private readonly string? _bucket;
    private readonly ILogger _logger;

    /// <param name="bucket">The bucket name, or null or empty to keep the files on the local disk.</param>
    public S3StorageService(IAmazonS3 s3, string? bucket, ILogger<S3StorageService>? logger = null)
    {
        _s3 = s3;
        _bucket = string.IsNullOrWhiteSpace(bucket) ? null : bucket.Trim();
        _logger = logger ?? NullLogger<S3StorageService>.Instance;
    }

    public static bool IsImageKey(string? key) => key is not null && ImageKey.IsMatch(key);

    public async Task<string> UploadJsonAsync(string json)
    {
        var key = $"{RawJsonPrefix}{Guid.NewGuid():N}.json";
        if (_bucket is null)
        {
            var file = LocalJsonPath(key);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, json);
            _logger.LogDebug("Raw data kept on the local disk at {Path} (no {Variable}).", file, BucketVariable);
            return key;
        }

        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket, Key = key, ContentBody = json, ContentType = "application/json"
        });
        return key;
    }

    public async Task<string> DownloadJsonAsync(string key)
    {
        if (!key.StartsWith(RawJsonPrefix, StringComparison.Ordinal))
            throw new ArgumentException("Invalid raw data key.", nameof(key));
        if (_bucket is null) return await File.ReadAllTextAsync(LocalJsonPath(key));

        using var response = await _s3.GetObjectAsync(_bucket, key);
        using var reader = new StreamReader(response.ResponseStream);
        return await reader.ReadToEndAsync();
    }

    public async Task<string> UploadImageAsync(Guid runId, byte[] jpeg)
    {
        var key = $"raw-images/{runId:N}/{Guid.NewGuid():N}.jpg";
        if (_bucket is null)
        {
            var file = LocalImagePath(key);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, jpeg);
            return key;
        }

        using var body = new MemoryStream(jpeg, writable: false);
        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket, Key = key, InputStream = body, ContentType = "image/jpeg"
        });
        return key;
    }

    public async Task<byte[]> DownloadImageAsync(string key)
    {
        if (!IsImageKey(key)) throw new ArgumentException("Invalid image key.", nameof(key));
        if (_bucket is null) return await File.ReadAllBytesAsync(LocalImagePath(key));

        using var response = await _s3.GetObjectAsync(_bucket, key);
        using var buffer = new MemoryStream();
        await response.ResponseStream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    // Only the file name of a raw data key is used, so a key can never point outside its folder.
    private static string LocalJsonPath(string key) =>
        Path.Combine(AppContext.BaseDirectory, LocalRoot, "raw-jobs", "facebook", Path.GetFileName(key));

    // Image keys are checked against ImageKey first, so they hold no path segments other than their own.
    private static string LocalImagePath(string key) =>
        Path.Combine(AppContext.BaseDirectory, LocalRoot, key.Replace('/', Path.DirectorySeparatorChar));
}
