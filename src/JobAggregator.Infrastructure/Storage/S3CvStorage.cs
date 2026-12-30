using JobAggregator.Application.Abstractions;
using Amazon.S3;
using Amazon.S3.Model;
using JobAggregator.Application.ApplyByEmail;

namespace JobAggregator.Infrastructure.Storage;

/// <summary>S3 bucket named by CV_BUCKET. Without it, CV upload is reported as not configured.</summary>
public sealed class S3CvStorage(IAmazonS3 s3) : ICvStorage
{
    public const string BucketVariable = "CV_BUCKET";

    private readonly string? bucket = Environment.GetEnvironmentVariable(BucketVariable) is { Length: > 0 } name ? name : null;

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

    private string Bucket => bucket ?? throw new InvalidOperationException($"{BucketVariable} is not configured.");
}
