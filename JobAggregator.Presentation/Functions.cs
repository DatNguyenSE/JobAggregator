using JobAggregator.BusinessLogic.Services.Scraping;
using Amazon.Lambda.Core;
using Amazon.Lambda.SQSEvents;
using JobAggregator.BusinessLogic;
using JobAggregator.BusinessLogic.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace JobAggregator.Presentation;

public class Functions
{
    private readonly IServiceProvider _services = LambdaServices.Create(services => services.AddBusinessLogic());

    // The fetch step runs without the database. Only older messages that carry just a run id fall back to _services.
    private readonly IServiceProvider _fetchServices = LambdaServices.CreateFetchOnly();

    public async Task DataFetcherHandler(SQSEvent sqsEvent, ILambdaContext context)
    {
        foreach (var record in sqsEvent.Records)
        {
            try
            {
                if (string.IsNullOrEmpty(record.Body))
                {
                    continue;
                }

                using (var fetchScope = _fetchServices.CreateScope())
                {
                    if (await fetchScope.ServiceProvider.GetRequiredService<IScrapeFetchService>()
                        .TryProcessAsync(record.Body))
                    {
                        continue;
                    }
                }

                using var scope = _services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IDataFetcherService>()
                    .ProcessScrapingRequestAsync(record.Body);
            }
            catch (Exception error)
            {
                context.Logger.LogLine($"Data fetch failed for SQS message {record.MessageId}: {error}");
                throw;
            }
        }
    }

    public async Task AIProcessorHandler(SQSEvent sqsEvent, ILambdaContext context)
    {
        foreach (var record in sqsEvent.Records)
        {
            using var scope = _services.CreateScope();
            try
            {
                await ProcessRecordAsync(record, scope.ServiceProvider);
            }
            catch (Exception error)
            {
                context.Logger.LogLine($"Job processing failed for SQS message {record.MessageId}: {error}");
                throw;
            }
        }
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
