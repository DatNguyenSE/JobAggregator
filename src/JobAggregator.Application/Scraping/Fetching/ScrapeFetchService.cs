using System.Text.Json;
using JobAggregator.Application.Diagnostics;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using JobAggregator.Application.Abstractions;

namespace JobAggregator.Application.Scraping.Fetching;

/// <summary>Names of the environment variables that hold the queue URLs. Empty means "run the step in this process".</summary>
public static class ScrapeQueues
{
    /// <summary>Queue of new runs waiting for the fetch step.</summary>
    public const string ScrapingQueueVariable = "SCRAPING_QUEUE_URL";

    /// <summary>Queue of fetched runs waiting for the processing step.</summary>
    public const string ProcessingQueueVariable = "AI_PROCESSING_QUEUE_URL";
}

/// <summary>
/// The fetch step of a scrape run without any database access, so the function that runs it can stay outside the VPC.
/// The queue message already carries the run's platform and criteria. The result goes to the AI processing queue: the
/// raw data key on success, or a user-facing error on failure. The processing step, which has the database, then
/// records the run's status.
/// </summary>
public interface IScrapeFetchService
{
    /// <summary>
    /// Handles a scraping queue message that carries its own platform and criteria. Returns false, doing nothing, for
    /// older messages that carry only a run id; those still need the database path (<see cref="IDataFetcherService"/>).
    /// </summary>
    Task<bool> TryProcessAsync(string rawMessageBody);
}

public sealed class ScrapeFetchService(
    IRawDataStorage storage, IMessageQueue messages, IEnumerable<IPlatformFetcher> fetchers,
    ILogger<ScrapeFetchService>? logger = null) : IScrapeFetchService
{
    private readonly ILogger _logger = logger ?? NullLogger<ScrapeFetchService>.Instance;

    public async Task<bool> TryProcessAsync(string rawMessageBody)
    {
        var message = ScrapeQueueMessage.Read(rawMessageBody);
        if (string.IsNullOrWhiteSpace(message.Platform) || string.IsNullOrWhiteSpace(message.CriteriaJson))
        {
            return false;
        }

        var runId = message.GetRunId();
        ScrapeTelemetry.SetPlatform(message.Platform);
        var fetcher = fetchers.FirstOrDefault(candidate => candidate.Platform == message.Platform)
            ?? throw new InvalidOperationException($"No fetcher is registered for platform '{message.Platform}'.");
        var queue = Environment.GetEnvironmentVariable(ScrapeQueues.ProcessingQueueVariable);
        if (string.IsNullOrWhiteSpace(queue))
        {
            throw new InvalidOperationException($"{ScrapeQueues.ProcessingQueueVariable} is not configured.");
        }

        var observedAt = DateTime.UtcNow;
        string next;
        try
        {
            var run = new ScrapeRun { Id = runId, Platform = message.Platform, CriteriaJson = message.CriteriaJson };
            var raw = await fetcher.FetchAsync(run);
            var key = await storage.UploadJsonAsync(raw);
            next = JsonSerializer.Serialize(new ScrapeQueueMessage { RunId = runId, RawDataKey = key, ScrapedAt = observedAt });
        }
        catch (Exception error)
        {
            _logger.LogError(error, "Run {RunId}: fetching from {Platform} failed", runId, message.Platform);
            // The error is handed to the processing step instead of being thrown, so the span is marked here.
            ScrapeTelemetry.Fail(error);
            next = JsonSerializer.Serialize(new ScrapeQueueMessage
            {
                RunId = runId, Errors = [UserMessage(error, message.Platform)]
            });
        }

        // A failure here is a real fault: it propagates so the queue retries the message.
        await messages.SendAsync(queue, next);
        return true;
    }

    /// <summary>What the run's owner is told when the fetch step fails. Never the exception text.</summary>
    internal static string UserMessage(Exception error, string platform) =>
        error is FacebookSearchException facebookError
            ? facebookError.UserMessage
            : $"Không thể lấy dữ liệu từ {platform}. Vui lòng thử lại sau.";
}
