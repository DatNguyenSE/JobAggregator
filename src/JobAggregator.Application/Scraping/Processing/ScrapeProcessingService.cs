using System.Text.Json;
using JobAggregator.Application.Diagnostics;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Scraping.Fetching;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Application.Scraping.Processing;

/// <summary>
/// The processing step of a run: reads the raw data the fetch step stored, hands it to the platform's workflow
/// (classification, extraction, saving) and closes the run. One run is processed by one worker at a time.
/// </summary>
public interface IScrapeProcessingService
{
    /// <summary>
    /// Processes one queue message of a run (<see cref="ScrapeQueueMessage"/>). <paramref name="publishedAt"/> is when
    /// the queue received it, the fallback for when the source was read. An error propagates so the queue retries.
    /// </summary>
    Task ProcessAsync(string body, DateTime? publishedAt = null);
}

/// <inheritdoc cref="IScrapeProcessingService"/>
public sealed class ScrapeProcessingService(IServiceProvider services, IScrapeRunRepository runs, IUnitOfWork unitOfWork,
    IRawDataStorage storage, IScrapeRunFinisher finisher, IServiceScopeFactory scopes, IMessageQueue messages,
    ILogger<ScrapeProcessingService>? logger = null, ICatalogCache? cache = null) : IScrapeProcessingService
{
    private const string SaveFailedMessage = "Không thể lưu kết quả cào. Vui lòng thử lại sau.";

    /// <summary>Jobs asked of the model when a legacy run recorded no limit.</summary>
    private const int LegacyDefaultLimit = 5;

    private readonly ILogger _logger = logger ?? NullLogger<ScrapeProcessingService>.Instance;

    public async Task ProcessAsync(string body, DateTime? publishedAt = null)
    {
        var message = ScrapeQueueMessage.Read(body);
        var runId = message.GetRunId();
        await using var processingLock = await unitOfWork.AcquireRunLockAsync(runId);
        var run = await runs.FindForUpdateAsync(runId);
        if (run is null || run.Status is ScrapeRunStatus.Complete or ScrapeRunStatus.Partial)
        {
            return;
        }
        ScrapeTelemetry.SetPlatform(run.Platform);

        try
        {
            int? sourceItemCount = null;
            var observedAt = message.ScrapedAt ?? publishedAt ?? run.StartedAt ?? run.CreatedAt;
            if (message.RawDataKey is { } key)
            {
                if (run.RawDataKey is null)
                {
                    // The fetch step has no database; keep the key so the run can be retried from its raw data.
                    run.RawDataKey = key;
                    await unitOfWork.SaveChangesAsync();
                }
                sourceItemCount = await ProcessSourceAsync(await storage.DownloadJsonAsync(key), run, observedAt);
            }
            else
            {
                foreach (var item in message.SourceResults ?? [])
                {
                    using var source = JsonDocument.Parse(item);
                    var root = source.RootElement;
                    var raw = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("Kind", out var kind) &&
                        kind.GetString() == "s3-source"
                        ? await storage.DownloadJsonAsync(root.GetProperty("Key").GetString()!)
                        : item;
                    sourceItemCount = await ProcessSourceAsync(raw, run, observedAt) ?? sourceItemCount;
                }

                if (!string.IsNullOrWhiteSpace(message.RawJsonData))
                {
                    sourceItemCount = await ProcessSourceAsync(message.RawJsonData, run, observedAt) ?? sourceItemCount;
                }
            }

            await finisher.FinishAsync(runId, message.Errors is { Count: > 0 } ? string.Join(" ", message.Errors) : null, sourceItemCount);
            // A run that continues in another invocation is not finished yet.
            if (!await ContinueIfTimeLimitedAsync(run, message, observedAt)) RecordClosed(run);
        }
        catch (Exception)
        {
            if (await MarkFailedAsync(runId) is { } closed) RecordClosed(closed);
            // The caller logs the error; it propagates so the queue retries the message and finally dead-letters it.
            throw;
        }

        // This process saved jobs, so the cached reads that count them are computed again.
        if (cache is not null) await cache.JobsChangedAsync();
    }

    /// <summary>
    /// Records how this step closed the run: on the step's span, and as one log line whose named values
    /// (Status, StopReason, Platform) can be counted in any log store. The queue delivers the message of a failed
    /// run again, so one run can be closed, and logged, more than once.
    /// </summary>
    private void RecordClosed(ScrapeRun run)
    {
        ScrapeTelemetry.Describe(run);
        _logger.LogInformation("Run {RunId} closed as {Status} ({StopReason}) on {Platform}: {Matched} matched, {Failed} failed",
            run.Id, run.Status, run.StopReason, run.Platform, run.InsertedCount + run.UpdatedCount + run.UnchangedCount,
            run.FailedCount);
    }

    /// <summary>
    /// Closes the run with an error from a fresh scope, because this one may hold a broken unit of work. Returns the
    /// run as it was closed (failed, or partial when some items were already handled), or null when that failed too.
    /// </summary>
    private async Task<ScrapeRun?> MarkFailedAsync(Guid runId)
    {
        try
        {
            using var errorScope = scopes.CreateScope();
            await errorScope.ServiceProvider.GetRequiredService<IScrapeRunFinisher>().FinishAsync(runId, SaveFailedMessage);
            // The finisher loaded the run into that scope's unit of work, so reading it back there needs no query.
            var errorRuns = errorScope.ServiceProvider.GetService<IScrapeRunRepository>();
            return errorRuns is null ? null : await errorRuns.FindForUpdateAsync(runId);
        }
        catch (Exception error)
        {
            _logger.LogError(error, "Run {RunId}: could not record the failed status", runId);
            return null;
        }
    }

    /// <summary>
    /// Queues the next part of a run that stopped on its time budget (see <see cref="ScrapeContinuation"/>).
    /// Returns true when the run was reopened and its next part is queued.
    /// </summary>
    private async Task<bool> ContinueIfTimeLimitedAsync(ScrapeRun run, ScrapeQueueMessage message, DateTime observedAt)
    {
        var queue = Environment.GetEnvironmentVariable(ScrapeQueues.ProcessingQueueVariable);
        if (string.IsNullOrWhiteSpace(queue)) return false;
        await unitOfWork.ReloadAsync(run);
        if (!ScrapeContinuation.ShouldContinue(run, message.ContinueCount, ScrapeContinuation.MaxContinuations(Environment.GetEnvironmentVariable)))
            return false;
        var next = message.ContinueCount + 1;
        var finished = (run.Status, run.CompletedAt, run.StartedAt, run.Message);
        ScrapeContinuation.Reopen(run, next, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync();
        try
        {
            await messages.SendAsync(queue, JsonSerializer.Serialize(new ScrapeQueueMessage
            {
                RunId = run.Id, RawDataKey = run.RawDataKey, ScrapedAt = observedAt, ContinueCount = next
            }));
            return true;
        }
        catch (Exception error)
        {
            // Keep the partial result; the owner can still use "Xử lý lại".
            (run.Status, run.CompletedAt, run.StartedAt, run.Message) = finished;
            await unitOfWork.SaveChangesAsync();
            _logger.LogWarning(error, "Run {RunId}: the next part could not be queued; the partial result is kept", run.Id);
            return false;
        }
    }

    private async Task<int?> ProcessSourceAsync(string raw, ScrapeRun run, DateTime observedAt)
    {
        using var criteria = JsonDocument.Parse(run.CriteriaJson);
        // Runs created before each platform had its own input record carry the shared criteria ("Sources").
        if (criteria.RootElement.TryGetProperty("Sources", out _))
        {
            if (raw.TrimStart().StartsWith('{'))
            {
                using var document = JsonDocument.Parse(raw);
                if (document.RootElement.TryGetProperty("Kind", out var kind) && kind.GetString() == FacebookPostBatch.BatchKind)
                {
                    return await services.GetRequiredKeyedService<IScrapeWorkflow>(Platforms.Facebook).ProcessAsync(raw, run, observedAt);
                }
            }

            if (raw.Trim() != "[]" && !LooksLikeJobList(raw))
            {
                raw = await services.GetRequiredService<LegacyScrapeNormalizer>()
                    .NormalizeAsync(raw, run.RequestedLimit > 0 ? run.RequestedLimit : LegacyDefaultLimit);
                var start = raw.IndexOf('[');
                var end = raw.LastIndexOf(']');
                raw = start >= 0 && end > start ? raw[start..(end + 1)] : "[]";
            }

            return await services.GetRequiredKeyedService<IScrapeWorkflow>(Platforms.Vieclam24h).ProcessAsync(raw, run, observedAt);
        }

        var workflow = services.GetRequiredKeyedService<IScrapeWorkflow>(run.Platform);
        return await workflow.ProcessAsync(raw, run, observedAt);
    }

    /// <summary>True for a JSON array of already structured jobs, which needs no model call.</summary>
    private static bool LooksLikeJobList(string raw) =>
        raw.TrimStart().StartsWith('[') && raw.Contains("\"Title\"") &&
        (raw.Contains("\"Platform\"") || raw.Contains("\"SalaryInfo\""));
}
