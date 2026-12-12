using Amazon.S3;
using Amazon.S3.Model;

namespace JobAggregator.BusinessLogic.Services.ApplyByEmail;

/// <summary>Private storage for CVs. The browser uploads straight to it with a short-lived signed URL.</summary>
public interface ICvStorage
{
    bool IsConfigured { get; }
    /// <summary>A signed PUT URL for one PDF at <paramref name="key"/>.</summary>
    string CreateUploadUrl(string key, DateTime expiresAt);
    /// <summary>The object size in bytes, or null when it does not exist.</summary>
    Task<long?> SizeAsync(string key, CancellationToken ct);
    /// <summary>At most <paramref name="maxBytes"/> bytes from the start of the object.</summary>
    Task<byte[]> ReadAsync(string key, long maxBytes, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

/// <summary>S3 bucket named by CV_BUCKET. Without it, CV upload is reported as not configured.</summary>
public sealed class S3CvStorage(IAmazonS3 s3) : ICvStorage
{
    private readonly string? bucket = Environment.GetEnvironmentVariable("CV_BUCKET") is { Length: > 0 } name ? name : null;

    public bool IsConfigured => bucket != null;

    public string CreateUploadUrl(string key, DateTime expiresAt) =>
        s3.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = Bucket, Key = key, Verb = HttpVerb.PUT, Expires = expiresAt, ContentType = CvService.PdfContentType
        });

    public async Task<long?> SizeAsync(string key, CancellationToken ct)
    {
        try { return (await s3.GetObjectMetadataAsync(Bucket, key, ct)).ContentLength; }
        catch (AmazonS3Exception error) when (error.StatusCode == System.Net.HttpStatusCode.NotFound) { return null; }
    }

    public async Task<byte[]> ReadAsync(string key, long maxBytes, CancellationToken ct)
    {
        using var response = await s3.GetObjectAsync(new GetObjectRequest
        {
            BucketName = Bucket, Key = key, ByteRange = new ByteRange(0, maxBytes - 1)
        }, ct);
        using var buffer = new MemoryStream();
        await response.ResponseStream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    public Task DeleteAsync(string key, CancellationToken ct) => s3.DeleteObjectAsync(Bucket, key, ct);

    private string Bucket => bucket ?? throw new InvalidOperationException("CV_BUCKET is not configured.");
}
