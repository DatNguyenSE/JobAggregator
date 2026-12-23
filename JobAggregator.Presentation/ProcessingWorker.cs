using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using JobAggregator.BusinessLogic;
using JobAggregator.BusinessLogic.Services.Scraping;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.Presentation;

/// <summary>
/// The AI Processor as a Fargate task (prod, docs/adr/0008). Step Functions starts one task per AIProcessingQueue
/// message and passes the pipe event in SCRAPE_EVENT. The task processes that run with the same service as
/// <see cref="Functions.AIProcessorHandler"/> and exits; a non-zero exit code makes Step Functions retry it.
/// Log lines are JSON with the same fields as the Lambda logs (level, message, RunId, Step, ElapsedMs).
/// </summary>
internal static class ProcessingWorker
{
    public const string Command = "process-scrape";
    public const string EventVariable = "SCRAPE_EVENT";

    public static async Task<int> RunAsync(Func<string, string?> environment, TextWriter output)
    {
        if (!TryReadMessage(environment(EventVariable), out var body, out var sentAt))
        {
            Log(output, "ERROR", null, $"{EventVariable} holds no SQS message body");
            return 2;
        }
        var runId = Functions.RunIdOf(body);
        var started = Stopwatch.GetTimestamp();
        Log(output, "INFO", runId, "process started");
        try
        {
            var services = LambdaServices.Create(collection => collection.AddBusinessLogic());
            using var scope = services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ScrapeProcessingService>().ProcessAsync(body, sentAt);
            Log(output, "INFO", runId, "process finished", Stopwatch.GetElapsedTime(started));
            return 0;
        }
        catch (Exception error)
        {
            Log(output, "ERROR", runId, "process failed", Stopwatch.GetElapsedTime(started), error);
            return 1;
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
            var record = document.RootElement;
            if (record.ValueKind == JsonValueKind.Array)
            {
                if (record.GetArrayLength() != 1) return false;
                record = record[0];
            }
            if (record.ValueKind != JsonValueKind.Object || !record.TryGetProperty("body", out var value)) return false;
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

    private static void Log(TextWriter output, string level, string? runId, string message, TimeSpan? elapsed = null,
        Exception? error = null)
    {
        var entry = new Dictionary<string, object?>
        {
            ["level"] = level,
            ["message"] = runId is null ? message : $"Run {runId}: {message}",
            ["RunId"] = runId,
            ["Step"] = "process",
        };
        if (elapsed is { } time) entry["ElapsedMs"] = (long)time.TotalMilliseconds;
        if (error is not null)
        {
            entry["errorType"] = error.GetType().FullName;
            entry["errorMessage"] = error.Message;
            entry["stackTrace"] = error.ToString();
        }
        output.WriteLine(JsonSerializer.Serialize(entry));
    }
}
