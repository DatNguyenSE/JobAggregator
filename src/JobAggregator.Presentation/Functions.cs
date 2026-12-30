using System.Diagnostics;
using System.Text.Json;
using JobAggregator.Application.Scraping;
using JobAggregator.Application.Scraping.Fetching;
using JobAggregator.Application.Scraping.Processing;
using Amazon.Lambda.Core;
using Amazon.Lambda.SQSEvents;
using JobAggregator.Application;
using JobAggregator.Application.Diagnostics;
using JobAggregator.Presentation.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Messaging;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace JobAggregator.Presentation;

/// <summary>
/// Queue and schedule handlers. Each SQS record is logged as structured JSON (LogFormat JSON in template.yaml) with its
/// RunId, so one CloudWatch Logs Insights query follows a run across the fetch and processing functions. With
/// telemetry on (an OTLP endpoint is configured) each record is also one span of its run's trace, and the same log
/// lines go to the log store behind that endpoint.
/// </summary>
public class Functions
{
    /// <summary>The name telemetry is filed under when the function sets no OTEL_SERVICE_NAME of its own.</summary>
    private const string ServiceName = "job-aggregator-functions";

    // One telemetry pipeline for the process, shared by both containers; null without an OTLP endpoint.
    private readonly ProcessTelemetry? _telemetry;
    private readonly ILogger? _telemetryLog;

    private readonly IServiceProvider _services;

    // The fetch step runs without the database. Only older messages that carry just a run id fall back to _services.
    private readonly IServiceProvider _fetchServices;

    public Functions()
    {
        var configuration = LambdaServices.BuildConfiguration();
        _telemetry = ProcessTelemetry.Start(configuration, ServiceName);
        _telemetryLog = _telemetry?.Logs.CreateLogger(typeof(Functions).FullName!);
        _services = LambdaServices.Create(services => services.AddApplication(), configuration: configuration, telemetry: _telemetry);
        _fetchServices = LambdaServices.CreateFetchOnly(configuration: configuration, telemetry: _telemetry);
    }

    public async Task DataFetcherHandler(SQSEvent sqsEvent, ILambdaContext context)
    {
        foreach (var record in sqsEvent.Records)
        {
            if (string.IsNullOrEmpty(record.Body))
            {
                continue;
            }
            await TrackAsync(context, ScrapeTelemetry.FetchStep, record, async () =>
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
            await TrackAsync(context, ScrapeTelemetry.ProcessStep, record, async () =>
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
        var step = ScrapeTelemetry.StartStep(ScrapeTelemetry.SweepStep, runId: null);
        try
        {
            using var scope = _services.CreateScope();
            var runs = scope.ServiceProvider.GetRequiredService<IScrapeRunService>();
            var now = DateTime.UtcNow;
            var closed = await runs.CloseStaleRunsAsync(null, now);
            var active = await runs.HasActiveRunsAsync();
            if (active) await scope.ServiceProvider.GetRequiredService<IStaleRunSweepSchedule>().PushBackAsync(now);
            step?.SetTag("scrape.sweep.closed", closed);
            const string summary = "Stale run sweep closed {Closed} runs older than {Minutes} minutes; runs still active: {Active}";
            context.Logger.LogInformation(summary, closed, ScrapeRunService.StaleRunMinutes, active);
            _telemetryLog?.LogInformation(summary, closed, ScrapeRunService.StaleRunMinutes, active);
        }
        catch (Exception error)
        {
            ScrapeTelemetry.Fail(step, error);
            throw;
        }
        finally
        {
            SendTelemetry(step);
        }
    }

    private async Task TrackAsync(ILambdaContext context, string step, SQSEvent.SQSMessage record, Func<Task> work)
    {
        var runId = RunIdOf(record.Body);
        var attempt = record.Attributes is not null && record.Attributes.TryGetValue("ApproximateReceiveCount", out var count)
            ? count : "1";
        var started = Stopwatch.GetTimestamp();
        // Continues the trace of whoever queued the message (QueueTrace). A message without one starts a new trace.
        var span = ScrapeTelemetry.StartStep(step, runId,
            MessageAttribute(record, QueueTrace.TraceParentAttribute), MessageAttribute(record, QueueTrace.TraceStateAttribute));
        span?.SetTag("messaging.message.id", record.MessageId);
        span?.SetTag("scrape.attempt", attempt);
        try
        {
            const string startedLine = "Run {RunId}: {Step} started (message {MessageId}, attempt {Attempt})";
            context.Logger.LogInformation(startedLine, runId, step, record.MessageId, attempt);
            _telemetryLog?.LogInformation(startedLine, runId, step, record.MessageId, attempt);
            await work();
            const string finishedLine = "Run {RunId}: {Step} finished in {ElapsedMs} ms";
            var elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            context.Logger.LogInformation(finishedLine, runId, step, elapsed);
            _telemetryLog?.LogInformation(finishedLine, runId, step, elapsed);
        }
        catch (Exception error)
        {
            ScrapeTelemetry.Fail(span, error);
            const string failedLine = "Run {RunId}: {Step} failed after {ElapsedMs} ms (message {MessageId}, attempt {Attempt})";
            var elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            context.Logger.LogError(error, failedLine, runId, step, elapsed, record.MessageId, attempt);
            _telemetryLog?.LogError(error, failedLine, runId, step, elapsed, record.MessageId, attempt);
            throw;
        }
        finally
        {
            SendTelemetry(span);
        }
    }

    /// <summary>
    /// Ends the step's span and sends what the step produced. Lambda freezes the process once the handler returns,
    /// so nothing may be left for the exporters' background threads.
    /// </summary>
    private void SendTelemetry(Activity? span)
    {
        span?.Dispose();
        _telemetry?.Flush();
    }

    /// <summary>The text of one of the message's own attributes, or null when the sender set none.</summary>
    private static string? MessageAttribute(SQSEvent.SQSMessage record, string name) =>
        record.MessageAttributes is not null && record.MessageAttributes.TryGetValue(name, out var attribute)
            ? attribute.StringValue
            : null;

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

        return services.GetRequiredService<IScrapeProcessingService>().ProcessAsync(record.Body, publishedAt);
    }
}
