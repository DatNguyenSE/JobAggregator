namespace JobAggregator.Application.Abstractions;

/// <summary>Downloads a post image and prepares the JPEG that is sent to the model.</summary>
public interface IImageLoader
{
    /// <exception cref="IOException">The image could not be downloaded or read.</exception>
    /// <exception cref="InvalidOperationException">The image is not allowed (host, size, dimensions).</exception>
    Task<byte[]> DownloadJpegAsync(string url);
}
