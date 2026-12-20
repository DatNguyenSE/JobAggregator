using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.BusinessLogic.Services.Scraping;

public sealed class ScrapeProcessingService(IServiceProvider services, AppDbContext db, IS3StorageService storage,
    IJobSearchService search, IServiceScopeFactory scopes, IAmazonSQS sqs)
{
    public async Task ProcessAsync(string body, DateTime? publishedAt = null)
    {
        var message = ScrapeQueueMessage.Read(body);
        var runId = message.GetRunId();
        await using var processingLock = await RunProcessingLock.AcquireAsync(db, runId);
        var run = await db.ScrapeRuns.FindAsync(runId);
        if (run is null || run.Status is ScrapeRunStatus.Complete or ScrapeRunStatus.Partial)
        {
            return;
        }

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
                    await db.SaveChangesAsync();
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

            await search.FinishAsync(runId, message.Errors is { Count: > 0 } ? string.Join(" ", message.Errors) : null, sourceItemCount);
            await ContinueIfTimeLimitedAsync(run, message, observedAt);
        }
        catch
        {
            try
            {
                using var errorScope = scopes.CreateScope();
                await errorScope.ServiceProvider.GetRequiredService<IJobSearchService>()
                    .FinishAsync(runId, "Không thể lưu kết quả cào. Vui lòng thử lại sau.");
            }
            catch (Exception error)
            {
                Console.WriteLine($"[ScrapeStatusUpdateFailed] Run={runId}: {error}");
            }

            throw;
        }
    }

    /// <summary>Queues the next part of a run that stopped on its time budget (see <see cref="ScrapeContinuation"/>).</summary>
    private async Task ContinueIfTimeLimitedAsync(ScrapeRun run, ScrapeQueueMessage message, DateTime observedAt)
    {
        var queue = Environment.GetEnvironmentVariable("AI_PROCESSING_QUEUE_URL");
        if (string.IsNullOrWhiteSpace(queue)) return;
        await db.Entry(run).ReloadAsync();
        if (!ScrapeContinuation.ShouldContinue(run, message.ContinueCount, ScrapeContinuation.MaxContinuations(Environment.GetEnvironmentVariable)))
            return;
        var next = message.ContinueCount + 1;
        var finished = (run.Status, run.CompletedAt, run.StartedAt, run.Message);
        ScrapeContinuation.Reopen(run, next, DateTime.UtcNow);
        await db.SaveChangesAsync();
        try
        {
            await sqs.SendMessageAsync(new SendMessageRequest
            {
                QueueUrl = queue,
                MessageBody = JsonSerializer.Serialize(new ScrapeQueueMessage
                {
                    RunId = run.Id, RawDataKey = run.RawDataKey, ScrapedAt = observedAt, ContinueCount = next
                })
            });
        }
        catch (Exception error)
        {
            // Keep the partial result; the owner can still use "Xử lý lại".
            (run.Status, run.CompletedAt, run.StartedAt, run.Message) = finished;
            await db.SaveChangesAsync();
            Console.WriteLine($"[ScrapeContinuationFailed] Run={run.Id}: {error.Message}");
        }
    }

    private async Task<int?> ProcessSourceAsync(string raw, ScrapeRun run, DateTime observedAt)
    {
        using var criteria = JsonDocument.Parse(run.CriteriaJson);
        if (criteria.RootElement.TryGetProperty("Sources", out _))
        {
            if (raw.TrimStart().StartsWith('{'))
            {
                using var document = JsonDocument.Parse(raw);
                if (document.RootElement.TryGetProperty("Kind", out var kind) && kind.GetString() == "facebook-group-posts")
                {
                    return await services.GetRequiredKeyedService<IScrapeWorkflow>("facebook").ProcessAsync(raw, run, observedAt);
                }
            }

            if (raw.Trim() != "[]" && !(raw.TrimStart().StartsWith('[') && raw.Contains("\"Title\"") &&
                (raw.Contains("\"Platform\"") || raw.Contains("\"SalaryInfo\""))))
            {
                raw = await services.GetRequiredService<LegacyScrapeNormalizer>().NormalizeAsync(raw, run.RequestedLimit > 0 ? run.RequestedLimit : 5);
                var start = raw.IndexOf('[');
                var end = raw.LastIndexOf(']');
                raw = start >= 0 && end > start ? raw[start..(end + 1)] : "[]";
            }

            return await services.GetRequiredKeyedService<IScrapeWorkflow>("vieclam24h").ProcessAsync(raw, run, observedAt);
        }

        var workflow = services.GetRequiredKeyedService<IScrapeWorkflow>(run.Platform);
        return await workflow.ProcessAsync(raw, run, observedAt);
    }
}
