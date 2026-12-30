using JobAggregator.Application.Abstractions;
using JobAggregator.Application.Mappings;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace JobAggregator.Infrastructure.Scraping;

/// <summary>
/// Downloads a Facebook post image and prepares the JPEG that is sent to the vision model (ImageSharp). An image
/// that cannot be decoded becomes an <see cref="InvalidDataException"/>, so the caller never sees ImageSharp types.
/// </summary>
public sealed class FacebookImageLoader(HttpClient? client = null) : IImageLoader
{
    private const int MaxBytes = 10 * 1024 * 1024;

    /// <summary>Shared client: no redirects, so a Facebook CDN host cannot bounce the request to another host.</summary>
    public static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(20) };

    private readonly HttpClient _client = client ?? Client;

    public Task<byte[]> DownloadJpegAsync(string url) => DownloadAsync(_client, url);

    public static async Task<byte[]> DownloadAsync(HttpClient client, string url)
    {
        if (!FacebookPostMappingExtensions.IsFacebookImageUrl(url))
            throw new InvalidOperationException("Unsupported Facebook image host.");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxBytes) throw new InvalidOperationException("Facebook image is too large.");
        using var input = await response.Content.ReadAsStreamAsync(cancellation.Token);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(chunk, cancellation.Token)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw new InvalidOperationException("Facebook image is too large.");
            buffer.Write(chunk, 0, read);
        }
        try
        {
            buffer.Position = 0;
            var info = Image.Identify(buffer) ?? throw new InvalidOperationException("Invalid image.");
            if ((long)info.Width * info.Height > 40_000_000) throw new InvalidOperationException("Facebook image dimensions are too large.");
            buffer.Position = 0;
            using var image = Image.Load(buffer);
            image.Mutate(x => x.AutoOrient().Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(1024, 1024) }));
            using var compressed = new MemoryStream();
            await image.SaveAsJpegAsync(compressed, new JpegEncoder { Quality = 80 }, cancellation.Token);
            return compressed.ToArray();
        }
        catch (ImageFormatException error)
        {
            throw new InvalidDataException("The Facebook image could not be decoded.", error);
        }
    }
}
