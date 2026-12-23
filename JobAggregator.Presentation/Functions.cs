using System.Diagnostics;
using System.Text.Json;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.BusinessLogic.Services.Scraping;
using Amazon.Lambda.Core;
using Amazon.Lambda.SQSEvents;
using JobAggregator.BusinessLogic;
using JobAggregator.BusinessLogic.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace JobAggregator.Presentation;

/// <summary>
/// Queue and schedule handlers. Each SQS record is logged as structured JSON (LogFormat JSON in template.yaml) with its
/// RunId, so one CloudWatch Logs Insights query follows a run across the fetch and processing functions.
/// </summary>
public class Functions
{
    private readonly IServiceProvider _services = LambdaServices.Create(services => services.AddBusinessLogic());

    // The fetch step runs without the database. Only older messages that carry just a run id fall back to _services.
    private readonly IServiceProvider _fetchServices = LambdaServices.CreateFetchOnly();

    public async Task DataFetcherHandler(SQSEvent sqsEvent, ILambdaContext context)
    {
        foreach (var record in sqsEvent.Records)
        {
            if (string.IsNullOrEmpty(record.Body))
            {
                continue;
            }
            await TrackAsync(context, "fetch", record, async () =>
            {
                using (var fetchScope = _fetchServices.CreateScope())
                {
                    if (await fetchScope.ServiceProvider.GetRequiredService<IScrapeFetchService>()
                        .TryProcessAsync(record.Body))
                    {
                        return;
                    }
                }

                using var scope = _services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IDataFetcherService>()
                    .ProcessScrapingRequestAsync(record.Body);
            });
        }
    }

    public async Task AIProcessorHandler(SQSEvent sqsEvent, ILambdaContext context)
    {
        foreach (var record in sqsEvent.Records)
        {
            await TrackAsync(context, "process", record, async () =>
            {
                using var scope = _services.CreateScope();
                await ProcessRecordAsync(record, scope.ServiceProvider);
            });
        }
    }

    /// <summary>
    /// Run by the shared one-time schedule an hour after the last run started (StaleRunSweepSchedule): closes runs stuck
    /// in pending, scraping or processing (a function that crashed or timed out never updates its run). While runs are
    /// still active it moves the schedule an hour later; once none is left, nothing runs until the next run starts.
    /// </summary>
    public async Task StaleRunSweepHandler(ILambdaContext context)
    {
        using var scope = _services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<JobCatalogService>();
        var now = DateTime.UtcNow;
        var closed = await catalog.CloseStaleRunsAsync(null, now);
        var active = await catalog.HasActiveRunsAsync();
        if (active) await scope.ServiceProvider.GetRequiredService<IStaleRunSweepSchedule>().PushBackAsync(now);
        context.Logger.LogInformation("Stale run sweep closed {Closed} runs older than {Minutes} minutes; runs still active: {Active}",
            closed, JobCatalogService.StaleRunMinutes, active);
    }

    private static async Task TrackAsync(ILambdaContext context, string step, SQSEvent.SQSMessage record, Func<Task> work)
    {
        var runId = RunIdOf(record.Body);
        var attempt = record.Attributes is not null && record.Attributes.TryGetValue("ApproximateReceiveCount", out var count)
            ? count : "1";
        var started = Stopwatch.GetTimestamp();
        context.Logger.LogInformation("Run {RunId}: {Step} started (message {MessageId}, attempt {Attempt})",
            runId, step, record.MessageId, attempt);
        try
        {
            await work();
            context.Logger.LogInformation("Run {RunId}: {Step} finished in {ElapsedMs} ms",
                runId, step, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (Exception error)
        {
            context.Logger.LogError(error, "Run {RunId}: {Step} failed after {ElapsedMs} ms (message {MessageId}, attempt {Attempt})",
                runId, step, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, record.MessageId, attempt);
            throw;
        }
    }

    /// <summary>RunId of a queue message, including messages from before the RunId contract (Criteria.RequestId).</summary>
    internal static string? RunIdOf(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("RunId", out var runId)) return runId.ToString();
            if (root.TryGetProperty("Criteria", out var criteria) && criteria.ValueKind == JsonValueKind.Object &&
                criteria.TryGetProperty("RequestId", out var requestId))
                return requestId.ToString();
        }
        catch (JsonException)
        {
            // Not JSON: logged without a run id; the handler reports the real error.
        }
        return null;
    }

    private static Task ProcessRecordAsync(SQSEvent.SQSMessage record, IServiceProvider services)
    {
        DateTime? publishedAt = null;
        if (record.Attributes is not null && record.Attributes.TryGetValue("SentTimestamp", out var timestamp) &&
            long.TryParse(timestamp, out var milliseconds))
        {
            publishedAt = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime;
        }

        return services.GetRequiredService<ScrapeProcessingService>().ProcessAsync(record.Body, publishedAt);
    }
}
