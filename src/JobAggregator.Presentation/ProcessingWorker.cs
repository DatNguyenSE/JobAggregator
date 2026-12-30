using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using JobAggregator.Application;
using JobAggregator.Application.Diagnostics;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Presentation.Logging;
using JobAggregator.Presentation.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using JobAggregator.Infrastructure.Messaging;

namespace JobAggregator.Presentation;

/// <summary>
/// The AI Processor as a Fargate task (prod, docs/adr/0008). Step Functions starts one task per AIProcessingQueue
/// message and passes the pipe event in SCRAPE_EVENT. The task processes that run with the same service as
/// <see cref="Functions.AIProcessorHandler"/> and exits; a non-zero exit code makes Step Functions retry it.
/// Log lines are JSON with the same fields as the Lambda logs (level, message, RunId, Step, ElapsedMs). With
/// telemetry on, the run is also one span of its trace and the same lines go to the log store behind it.
/// </summary>
internal static class ProcessingWorker
{
    public const string Command = "process-scrape";
    public const string EventVariable = "SCRAPE_EVENT";

    /// <summary>The name telemetry is filed under when the task sets no OTEL_SERVICE_NAME of its own.</summary>
    private const string ServiceName = "job-aggregator-processor";

    /// <summary>Exit codes: Step Functions retries the task on <see cref="Failed"/>; a missing event is not retried.</summary>
    private const int Succeeded = 0, Failed = 1, NoEvent = 2;

    public static async Task<int> RunAsync(Func<string, string?> environment, TextWriter output)
    {
        // The worker's own lines and the services' log entries share one writer and one format.
        using var log = new JsonLineLoggerProvider(output);
        var pipeEvent = environment(EventVariable);
        if (!TryReadMessage(pipeEvent, out var body, out var sentAt))
        {
            Log(log, null, LogLevel.Error, null, $"{EventVariable} holds no SQS message body");
            return NoEvent;
        }
        var runId = Functions.RunIdOf(body);
        var started = Stopwatch.GetTimestamp();
        Log(log, null, LogLevel.Information, runId, "process started");
        // Outlives the run and its last log line: disposing it is what sends them before the task exits.
        ProcessTelemetry? telemetry = null;
        ILogger? telemetryLog = null;
        try
        {
            var configuration = LambdaServices.BuildConfiguration();
            telemetry = ProcessTelemetry.Start(configuration, ServiceName);
            telemetryLog = telemetry?.Logs.CreateLogger(typeof(ProcessingWorker).FullName!);
            await using var services = LambdaServices.Create(collection => collection.AddApplication(),
                logging => logging.AddProvider(log), configuration, telemetry);
            // Continues the trace of whoever queued the message (QueueTrace). A message without one starts a new trace.
            var (traceParent, traceState) = ReadTraceContext(pipeEvent);
            using var span = ScrapeTelemetry.StartStep(ScrapeTelemetry.ProcessStep, runId, traceParent, traceState);
            try
            {
                using var scope = services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>().ProcessAsync(body, sentAt);
            }
            catch (Exception error)
            {
                // Logged here, while the span is open, so the line carries the trace it belongs to.
                ScrapeTelemetry.Fail(span, error);
                Log(log, telemetryLog, LogLevel.Error, runId, "process failed", Stopwatch.GetElapsedTime(started), error);
                return Failed;
            }
            Log(log, telemetryLog, LogLevel.Information, runId, "process finished", Stopwatch.GetElapsedTime(started));
            return Succeeded;
        }
        catch (Exception error)
        {
            // The worker could not start (configuration, a secret, the services): no run was processed.
            Log(log, telemetryLog, LogLevel.Error, runId, "process failed", Stopwatch.GetElapsedTime(started), error);
            return Failed;
        }
        finally
        {
            telemetry?.Dispose();
        }
    }

    /// <summary>
    /// Body and SentTimestamp of the one SQS record in the pipe event: an array with that record (batch size 1) or
    /// the record itself. EventBridge Pipes may hand over a JSON body already parsed, so an object body is turned back
    /// into the text the queue holds.
    /// </summary>
    internal static bool TryReadMessage(string? json, out string body, out DateTime? sentAt)
    {
        body = "";
        sentAt = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!TryGetRecord(document, out var record) || !record.TryGetProperty("body", out var value)) return false;
            body = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? "",
                JsonValueKind.Object or JsonValueKind.Array => value.GetRawText(),
                _ => "",
            };
            if (record.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object &&
                attributes.TryGetProperty("SentTimestamp", out var sent) &&
                long.TryParse(sent.ValueKind == JsonValueKind.String ? sent.GetString() : sent.GetRawText(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out var milliseconds))
            {
                sentAt = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime;
            }
            return body.Length > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// The trace the sender wrote into the record's message attributes (<see cref="QueueTrace"/>). Both are null
    /// when the record carries none or cannot be read, and the worker then starts a trace of its own.
    /// </summary>
    internal static (string? TraceParent, string? TraceState) ReadTraceContext(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return (null, null);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!TryGetRecord(document, out var record) ||
                !record.TryGetProperty("messageAttributes", out var attributes) || attributes.ValueKind != JsonValueKind.Object)
                return (null, null);
            return (Text(QueueTrace.TraceParentAttribute), Text(QueueTrace.TraceStateAttribute));

            string? Text(string name) =>
                attributes.TryGetProperty(name, out var attribute) && attribute.ValueKind == JsonValueKind.Object &&
                attribute.TryGetProperty("stringValue", out var text) && text.ValueKind == JsonValueKind.String
                    ? text.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    /// <summary>The one SQS record of the pipe event: the event itself, or the only element of an array.</summary>
    private static bool TryGetRecord(JsonDocument document, out JsonElement record)
    {
        record = document.RootElement;
        if (record.ValueKind == JsonValueKind.Array)
        {
            if (record.GetArrayLength() != 1) return false;
            record = record[0];
        }
        return record.ValueKind == JsonValueKind.Object;
    }

    /// <summary>
    /// A line of the worker itself, with the fields the Lambda handlers log for a queue record. With telemetry on,
    /// the same line and fields also go to <paramref name="telemetryLog"/>.
    /// </summary>
    private static void Log(JsonLineLoggerProvider log, ILogger? telemetryLog, LogLevel level, string? runId, string message,
        TimeSpan? elapsed = null, Exception? error = null)
    {
        var values = new List<KeyValuePair<string, object?>> { new("RunId", runId), new("Step", ScrapeTelemetry.ProcessStep) };
        if (elapsed is { } time) values.Add(new("ElapsedMs", (long)time.TotalMilliseconds));
        var line = runId is null ? message : $"Run {runId}: {message}";
        log.Write(JsonLineLoggerProvider.LevelName(level), line, values, error);
        telemetryLog?.Log(level, default, values, error, (_, _) => line);
    }
}
