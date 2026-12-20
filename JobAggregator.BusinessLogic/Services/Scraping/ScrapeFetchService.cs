using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.BusinessLogic.Services.Scrapers;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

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
    IS3StorageService storage, IAmazonSQS sqs, IEnumerable<IPlatformFetcher> fetchers) : IScrapeFetchService
{
    public async Task<bool> TryProcessAsync(string rawMessageBody)
    {
        var message = ScrapeQueueMessage.Read(rawMessageBody);
        if (string.IsNullOrWhiteSpace(message.Platform) || string.IsNullOrWhiteSpace(message.CriteriaJson))
        {
            return false;
        }

        var runId = message.GetRunId();
        var fetcher = fetchers.FirstOrDefault(candidate => candidate.Platform == message.Platform)
            ?? throw new InvalidOperationException($"No fetcher is registered for platform '{message.Platform}'.");
        var queue = Environment.GetEnvironmentVariable("AI_PROCESSING_QUEUE_URL");
        if (string.IsNullOrWhiteSpace(queue))
        {
            throw new InvalidOperationException("AI_PROCESSING_QUEUE_URL is not configured.");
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
            Console.WriteLine($"[ScrapeFailed] Run={runId}: {error}");
            var text = error is FacebookSearchException facebookError
                ? facebookError.UserMessage
                : $"Không thể lấy dữ liệu từ {message.Platform}. Vui lòng thử lại sau.";
            next = JsonSerializer.Serialize(new ScrapeQueueMessage { RunId = runId, Errors = [text] });
        }

        // A failure here is a real fault: it propagates so the queue retries the message.
        await sqs.SendMessageAsync(new SendMessageRequest { QueueUrl = queue, MessageBody = next });
        return true;
    }
}
