namespace JobAggregator.Application.Abstractions;

/// <summary>Where a run's raw scrape data and staged post images are kept: S3 on AWS, the local disk in development.</summary>
public interface IRawDataStorage
{
    /// <summary>Stores the raw JSON a fetch step produced and returns its key.</summary>
    Task<string> UploadJsonAsync(string json);

    /// <summary>Reads raw JSON stored by <see cref="UploadJsonAsync"/>.</summary>
    Task<string> DownloadJsonAsync(string key);

    /// <summary>Stores a prepared JPEG of a post image under <c>raw-images/{run}/{id}.jpg</c> and returns its key.</summary>
    Task<string> UploadImageAsync(Guid runId, byte[] jpeg) => throw new NotSupportedException();

    /// <summary>Reads an image stored by <see cref="UploadImageAsync"/>. Only keys of that exact shape are accepted.</summary>
    Task<byte[]> DownloadImageAsync(string key) => throw new NotSupportedException();
}
