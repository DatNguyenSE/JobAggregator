using JobAggregator.Application.Abstractions;
using System.Text.Json;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.Scraping.Processing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Infrastructure.Scraping;

/// <summary>
/// Runs right after a Facebook group is read, in the function that already has internet access. For each post the
/// vision model will look at, it downloads the images, prepares the JPEG sent to the model and stores it, then records
/// the storage keys on the post. The processing step then needs no internet, and a retry still has the images after
/// the short-lived Facebook CDN links have expired. Staging is best effort: a post whose images cannot all be staged
/// is left untouched, and the processing step falls back to the original URLs for it.
/// </summary>
public sealed class FacebookImageStager(
    IRawDataStorage storage, HttpClient? client = null, TimeSpan? budget = null, int parallelism = 3,
    ILogger<FacebookImageStager>? logger = null)
{
    /// <summary>Total time allowed for staging, so a slow CDN cannot push the function past its timeout.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(40);

    /// <summary>The vision model accepts at most this many images in one request.</summary>
    public const int MaxImagesPerPost = 20;

    private readonly HttpClient _client = client ?? FacebookImageLoader.Client;
    private readonly ILogger _logger = logger ?? NullLogger<FacebookImageStager>.Instance;

    /// <summary>Returns the batch JSON with <see cref="FacebookRawPost.ImageKeys"/> filled where staging succeeded.</summary>
    public async Task<string> StageAsync(string rawJson, Guid runId)
    {
        FacebookPostBatch? batch;
        try { batch = JsonSerializer.Deserialize<FacebookPostBatch>(rawJson); }
        catch (JsonException) { return rawJson; }
        if (batch is null) return rawJson;

        var targets = batch.Posts.Where(post => post.ImageKeys.Count == 0 &&
            post.ImageUrls.Count is > 0 and <= MaxImagesPerPost && FacebookJobExtractor.NeedsVision(post) &&
            post.ImageUrls.All(FacebookPostMappingExtensions.IsFacebookImageUrl)).ToList();
        if (targets.Count == 0) return rawJson;

        using var deadline = new CancellationTokenSource(budget ?? DefaultBudget);
        using var gate = new SemaphoreSlim(Math.Max(1, parallelism));
        await Task.WhenAll(targets.Select(post => StagePostAsync(post, runId, gate, deadline.Token)));
        return JsonSerializer.Serialize(batch);
    }

    private async Task StagePostAsync(FacebookRawPost post, Guid runId, SemaphoreSlim gate, CancellationToken token)
    {
        try
        {
            await gate.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            var keys = new List<string>();
            foreach (var url in post.ImageUrls)
            {
                token.ThrowIfCancellationRequested();
                var jpeg = await FacebookImageLoader.DownloadAsync(_client, url).WaitAsync(token);
                keys.Add(await storage.UploadImageAsync(runId, jpeg).WaitAsync(token));
            }

            post.ImageKeys = keys;
        }
        catch (Exception error)
        {
            // Best effort by design: any failure leaves the post on its original URLs.
            _logger.LogInformation("Run {RunId}: images of post {PostId} were not staged ({ErrorType}); the original URLs stay in use",
                runId, post.ExternalId, error.GetType().Name);
        }
        finally
        {
            gate.Release();
        }
    }
}
