using System.Text.Json;
using JobAggregator.Application.Diagnostics;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Application.Scraping.Fetching;

/// <summary>
/// The fetch step with database access: used on a developer machine (no queue) and for older queue messages that
/// carry only a run id. Deployed runs go through <see cref="ScrapeFetchService"/>, which needs no database.
/// </summary>
internal sealed class DataFetcherService(
    IRawDataStorage storage,
    IScrapeRunRepository runs,
    IUnitOfWork unitOfWork,
    IMessageQueue messages,
    IServiceScopeFactory scopes,
    IServiceProvider services,
    ILogger<DataFetcherService>? logger = null) : IDataFetcherService
{
    private readonly ILogger _logger = logger ?? NullLogger<DataFetcherService>.Instance;

    public async Task ProcessScrapingRequestAsync(string rawMessageBody)
    {
        var message = ScrapeQueueMessage.Read(rawMessageBody);
        var run = await runs.FindForUpdateAsync(message.GetRunId())
            ?? throw new InvalidOperationException("Unknown scrape run.");

        if (run.Status is ScrapeRunStatus.Complete or ScrapeRunStatus.Partial or ScrapeRunStatus.Failed)
        {
            return;
        }

        ScrapeTelemetry.SetPlatform(run.Platform);
        var observedAt = run.StartedAt ?? run.CreatedAt;
        if (run.RawDataKey is null)
        {
            observedAt = DateTime.UtcNow;
            // Claim the run: a second delivery of the same message finds it already scraping and stops.
            var claimed = await runs.ClaimPendingAsync(run.Id, observedAt);
            if (claimed == 0)
            {
                return;
            }

            await unitOfWork.ReloadAsync(run);
            try
            {
                var workflow = services.GetRequiredKeyedService<IScrapeWorkflow>(run.Platform);
                var raw = await workflow.FetchAsync(run);

                run.RawDataKey = await storage.UploadJsonAsync(raw);
                run.Status = ScrapeRunStatus.Processing;
                await unitOfWork.SaveChangesAsync();
            }
            catch (Exception error)
            {
                run.RawDataKey = null;
                run.Status = ScrapeRunStatus.Failed;
                run.CompletedAt = DateTime.UtcNow;
                run.Message = ScrapeFetchService.UserMessage(error, run.Platform);
                _logger.LogError(error, "Run {RunId}: fetching from {Platform} failed", run.Id, run.Platform);
                await unitOfWork.SaveChangesAsync();
                ScrapeTelemetry.Fail(error);
                return;
            }
        }

        var processingMessage = JsonSerializer.Serialize(new ScrapeQueueMessage
        {
            RunId = run.Id, RawDataKey = run.RawDataKey, ScrapedAt = observedAt
        });
        var queue = Environment.GetEnvironmentVariable(ScrapeQueues.ProcessingQueueVariable);
        if (!string.IsNullOrWhiteSpace(queue))
        {
            // A redelivery can reuse the raw artifact already saved on the run.
            await messages.SendAsync(queue, processingMessage);
            return;
        }

        // No queue (a developer machine): the processing step follows in this process, under its own span.
        using var scope = scopes.CreateScope();
        using var step = ScrapeTelemetry.StartStep(ScrapeTelemetry.ProcessStep, run.Id.ToString());
        try
        {
            await scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>().ProcessAsync(processingMessage);
        }
        catch (Exception error)
        {
            ScrapeTelemetry.Fail(step, error);
            throw;
        }
    }
}
