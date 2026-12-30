using JobAggregator.Application.Abstractions;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.Scraping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Infrastructure.Scraping;

/// <summary>
/// Reads the posts of one public Facebook group through Apify: the group feed (first actor) or a keyword search inside
/// the group (second actor). Returns a <see cref="FacebookPostBatch"/> as JSON; nothing is classified here.
/// </summary>
public sealed class FacebookGroupScraper
{
    public const string ActorId = "apify~facebook-groups-scraper";
    public const string SearchActorId = "scrapysocial~facebook-scraper";

    private const string ApiBaseUrl = "https://api.apify.com/v2/";
    private const string DateFilterFormat = "yyyy-MM-dd";

    // The actor may run for 3 minutes; the client waits a little longer and still ends inside the 5 minute fetch function.
    private const int ActorTimeoutSeconds = 180;
    private static readonly TimeSpan ClientDeadline = TimeSpan.FromSeconds(230);
    private const int PollWaitSeconds = 20;

    private readonly HttpClient _client;
    private readonly string _token;
    private readonly Func<string, Task>? _onRunStarted;
    private readonly ILogger _logger;

    public FacebookGroupScraper(HttpClient client, string token, Func<string, Task>? onRunStarted = null,
        ILogger<FacebookGroupScraper>? logger = null)
    {
        _client = client;
        _onRunStarted = onRunStarted;
        _logger = logger ?? NullLogger<FacebookGroupScraper>.Instance;
        _token = !string.IsNullOrWhiteSpace(token) ? token :
            throw new InvalidOperationException("APIFY_API_KEY is required for Facebook scraping.");
    }

    public async Task<string> ScrapeJobsAsJsonAsync(FacebookScrapeInput criteria, int maxJobs)
    {
        if (maxJobs <= 0) throw new ArgumentOutOfRangeException(nameof(maxJobs));
        var input = FacebookGroupInput.Build(criteria, maxJobs);
        var limit = Math.Min(maxJobs, ReadCap.Ceiling);
        var actor = string.IsNullOrWhiteSpace(criteria.FacebookSearchKeyword) ? ActorId : SearchActorId;
        using var deadline = new CancellationTokenSource(ClientDeadline);
        var cancellation = deadline.Token;

        using var started = await SendAsync(HttpMethod.Post,
            $"acts/{actor}/runs?timeout={ActorTimeoutSeconds}", input, cancellation);
        var run = started.RootElement.GetProperty("data");
        var runId = run.GetProperty("id").GetString() ?? throw new JsonException("Missing Apify run ID.");
        _logger.LogInformation("Apify run {ApifyRunId} started with actor {Actor}", runId, actor);
        if (_onRunStarted != null) await _onRunStarted(runId);

        var (datasetId, costUsd) = await WaitForDatasetAsync(run, runId, cancellation);
        var batch = await ReadDatasetAsync(datasetId, runId, limit, criteria.ExcludedExternalIds, cancellation);
        batch.ApifyCostUsd = costUsd;
        _logger.LogInformation(
            "Apify run {ApifyRunId}: {DatasetItems} dataset items, {UsablePosts} usable posts, {Skipped} skipped",
            runId, batch.SourceItemCount, batch.Posts.Count, batch.SourceItemCount - batch.Posts.Count);
        return JsonSerializer.Serialize(batch);
    }

    /// <summary>
    /// Polls the actor run until it succeeds and returns the id of its dataset, with what Apify charged for the run
    /// (<c>usageTotalUsd</c>) when it says so.
    /// </summary>
    private async Task<(string DatasetId, decimal? CostUsd)> WaitForDatasetAsync(JsonElement run, string runId,
        CancellationToken cancellation)
    {
        var status = run.GetProperty("status").GetString();
        var datasetId = run.GetProperty("defaultDatasetId").GetString();
        var costUsd = CostOf(run);
        while (status != "SUCCEEDED")
        {
            if (status is "FAILED" or "ABORTED" or "TIMED-OUT")
                throw new InvalidOperationException($"Facebook Apify run {runId} ended with {status}.");
            await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
            using var polled = await SendAsync(HttpMethod.Get,
                $"actor-runs/{Uri.EscapeDataString(runId)}?waitForFinish={PollWaitSeconds}", null, cancellation);
            var data = polled.RootElement.GetProperty("data");
            status = data.GetProperty("status").GetString();
            datasetId = data.GetProperty("defaultDatasetId").GetString();
            costUsd = CostOf(data) ?? costUsd;
        }
        return !string.IsNullOrWhiteSpace(datasetId)
            ? (datasetId, costUsd)
            : throw new JsonException("Missing Apify dataset ID.");
    }

    private static decimal? CostOf(JsonElement run) =>
        run.TryGetProperty("usageTotalUsd", out var usage) && usage.ValueKind == JsonValueKind.Number &&
        usage.TryGetDecimal(out var usd) && usd >= 0 ? Math.Round(usd, 4, MidpointRounding.AwayFromZero) : null;

    /// <summary>Reads the dataset page by page, including Apify error records (so not with clean=true).</summary>
    private async Task<FacebookPostBatch> ReadDatasetAsync(string datasetId, string runId, int limit,
        string[]? excludedExternalIds, CancellationToken cancellation)
    {
        var batch = new FacebookPostBatch();
        var seen = new HashSet<string>(excludedExternalIds ?? []);
        var offset = 0;
        while (offset < limit)
        {
            using var dataset = await SendAsync(HttpMethod.Get,
                $"datasets/{Uri.EscapeDataString(datasetId)}/items?format=json&offset={offset}&limit={limit - offset}",
                null, cancellation);
            if (dataset.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("Invalid Apify dataset.");
            var count = dataset.RootElement.GetArrayLength();
            if (count == 0) break;
            foreach (var item in dataset.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("error", out var error))
                {
                    var code = error.ValueKind == JsonValueKind.String ? error.GetString() : "";
                    // Do not echo arbitrary upstream descriptions, URLs or credentials into the UI.
                    throw new FacebookSearchException(runId,
                        code == FacebookSearchException.NoItems ? FacebookSearchException.NoItems : FacebookSearchException.SourceError);
                }
                var post = item.ToFacebookPost();
                if (post != null && seen.Add(post.ExternalId)) batch.Posts.Add(post);
            }
            offset += count;
        }
        batch.SourceItemCount = offset;
        return batch;
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, object? body,
        CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(method, ApiBaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await _client.SendAsync(request, cancellation);
        // Do not log response bodies or credentials. Failures must reach the request error state.
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
    }
}
