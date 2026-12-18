using System.Text.Json;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.BusinessLogic.Services.Scraping;

public sealed class ScrapeProcessingService(IServiceProvider services, AppDbContext db, IS3StorageService storage,
    IJobSearchService search, IServiceScopeFactory scopes)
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
