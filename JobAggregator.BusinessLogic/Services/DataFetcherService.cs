using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.BusinessLogic.Services.Scrapers;
using JobAggregator.BusinessLogic.Services.Scraping;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.BusinessLogic.Services;

internal sealed class DataFetcherService(
    IS3StorageService storage,
    AppDbContext db,
    IAmazonSQS sqs,
    IServiceScopeFactory scopes,
    IServiceProvider services) : IDataFetcherService
{
    public async Task ProcessScrapingRequestAsync(string rawMessageBody)
    {
        var message = ScrapeQueueMessage.Read(rawMessageBody);
        var run = await db.ScrapeRuns.FindAsync(message.GetRunId())
            ?? throw new InvalidOperationException("Unknown scrape run.");

        if (run.Status is ScrapeRunStatus.Complete or ScrapeRunStatus.Partial or ScrapeRunStatus.Failed)
        {
            return;
        }

        var observedAt = run.StartedAt ?? run.CreatedAt;
        if (run.RawDataKey is null)
        {
            observedAt = DateTime.UtcNow;
            var claimed = await db.ScrapeRuns
                .Where(candidate => candidate.Id == run.Id && candidate.Status == ScrapeRunStatus.Pending)
                .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.Status, ScrapeRunStatus.Scraping)
                    .SetProperty(candidate => candidate.StartedAt, observedAt));
            if (claimed == 0)
            {
                return;
            }

            await db.Entry(run).ReloadAsync();
            try
            {
                var workflow = services.GetRequiredKeyedService<IScrapeWorkflow>(run.Platform);
                var raw = await workflow.FetchAsync(run);

                run.RawDataKey = await storage.UploadJsonAsync(raw);
                run.Status = ScrapeRunStatus.Processing;
                await db.SaveChangesAsync();
            }
            catch (Exception error)
            {
                run.RawDataKey = null;
                run.Status = ScrapeRunStatus.Failed;
                run.CompletedAt = DateTime.UtcNow;
                run.Message = error is FacebookSearchException facebookError
                    ? facebookError.UserMessage
                    : $"Không thể lấy dữ liệu từ {run.Platform}. Vui lòng thử lại sau.";
                Console.WriteLine($"[ScrapeFailed] Run={run.Id}: {error}");
                await db.SaveChangesAsync();
                return;
            }
        }

        var processingMessage = JsonSerializer.Serialize(new ScrapeQueueMessage
        {
            RunId = run.Id, RawDataKey = run.RawDataKey, ScrapedAt = observedAt
        });
        var queue = Environment.GetEnvironmentVariable("AI_PROCESSING_QUEUE_URL");
        if (!string.IsNullOrWhiteSpace(queue))
        {
            // A redelivery can reuse the raw artifact already saved on the run.
            await sqs.SendMessageAsync(new SendMessageRequest { QueueUrl = queue, MessageBody = processingMessage });
            return;
        }

        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ScrapeProcessingService>().ProcessAsync(processingMessage);
    }
}
