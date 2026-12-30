using Amazon.BedrockRuntime;
using Amazon.KeyManagementService;
using Amazon.S3;
using Amazon.Scheduler;
using Amazon.SQS;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Ai;
using JobAggregator.Infrastructure.Google;
using JobAggregator.Infrastructure.Messaging;
using JobAggregator.Infrastructure.Networking;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Infrastructure.Scheduling;
using JobAggregator.Infrastructure.Scraping;
using JobAggregator.Infrastructure.Security;
using JobAggregator.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JobAggregator.Infrastructure;

/// <summary>One HTTP client for Google's OAuth and Gmail endpoints, reused across requests.</summary>
internal static class GoogleHttp
{
    public static readonly HttpClient Client = new(Ipv6Egress.CreateHandler(allowAutoRedirect: false))
    {
        Timeout = TimeSpan.FromSeconds(20)
    };
}

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Every port of the Application layer: PostgreSQL, the AWS services (SQS, S3, Bedrock, KMS, EventBridge
    /// Scheduler), the scrape sources and Google. The host still supplies GmailOptions (section Gmail).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPersistence(configuration);
        services.AddFetchInfrastructure();
        services.AddSingleton<IGroupNameResolver, FacebookGroupNameResolver>();

        // Apply by email: CV files, the Gmail token key, Google OAuth and Gmail.
        services.AddScoped<ICvStorage, S3CvStorage>();
        services.AddSingleton<IAmazonKeyManagementService>(_ =>
        {
            // KMS has IPv6 only on its dual-stack endpoint (Ipv6Egress, prod VPC).
            var config = Ipv6Egress.Apply(new AmazonKeyManagementServiceConfig { RegionEndpoint = AwsClients.Region }, dualStack: true);
            return AwsClients.Create<IAmazonKeyManagementService>(
                () => new AmazonKeyManagementServiceClient(config),
                credentials => new AmazonKeyManagementServiceClient(credentials, config));
        });
        services.AddScoped<ITokenProtector, KmsTokenProtector>();
        services.AddScoped<IGoogleOAuthClient>(provider =>
            new GoogleOAuthClient(GoogleHttp.Client, provider.GetRequiredService<GmailOptions>()));
        services.AddScoped<IApplyMailSender>(_ => new GmailApplySender(GoogleHttp.Client));

        // The model that reads the posts.
        services.AddSingleton<IAmazonBedrockRuntime>(_ =>
        {
            // Bedrock has no IPv6 endpoint, so its client keeps the default connection (docs/adr/0008).
            var region = AwsClients.Region;
            return AwsClients.Create<IAmazonBedrockRuntime>(
                () => new AmazonBedrockRuntimeClient(region),
                credentials => new AmazonBedrockRuntimeClient(credentials, region));
        });
        services.AddSingleton<ILanguageModel, BedrockLanguageModel>();

        // One shared stale-run sweep schedule, moved an hour later by every new run (StaleRunSweepSchedule).
        services.AddSingleton<IAmazonScheduler>(_ =>
        {
            // EventBridge Scheduler has IPv6 only on its dual-stack endpoint (Ipv6Egress, prod VPC).
            var config = Ipv6Egress.Apply(new AmazonSchedulerConfig { RegionEndpoint = AwsClients.Region }, dualStack: true);
            return AwsClients.Create<IAmazonScheduler>(
                () => new AmazonSchedulerClient(config),
                credentials => new AmazonSchedulerClient(credentials, config));
        });
        services.AddSingleton(_ => SweepScheduleSettings.From(Environment.GetEnvironmentVariable));
        services.AddSingleton<IStaleRunSweepSchedule, StaleRunSweepSchedule>();
        return services;
    }

    /// <summary>
    /// What the fetch step needs and nothing that touches the database: the queues, raw-data storage, the image
    /// loader and the platform fetchers. DataFetcherFunction runs on this alone, so it can stay outside the VPC.
    /// </summary>
    public static IServiceCollection AddFetchInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IAmazonSQS>(_ =>
        {
            // SQS has IPv6 only on its dual-stack endpoint (Ipv6Egress, prod VPC).
            var config = Ipv6Egress.Apply(new AmazonSQSConfig { RegionEndpoint = AwsClients.Region }, dualStack: true);
            return AwsClients.Create<IAmazonSQS>(
                () => new AmazonSQSClient(config),
                credentials => new AmazonSQSClient(credentials, config));
        });
        services.AddSingleton<IMessageQueue, SqsMessageQueue>();

        services.AddSingleton<IAmazonS3>(_ =>
        {
            // IPv4 on purpose: in the VPC, S3 goes through the free gateway endpoint.
            var config = Ipv6Egress.Apply(new AmazonS3Config { RegionEndpoint = AwsClients.Region });
            return AwsClients.Create<IAmazonS3>(
                () => new AmazonS3Client(config),
                credentials => new AmazonS3Client(credentials, config));
        });
        services.AddScoped<IRawDataStorage>(provider => new S3StorageService(
            provider.GetRequiredService<IAmazonS3>(),
            Environment.GetEnvironmentVariable(S3StorageService.BucketVariable),
            provider.GetService<ILogger<S3StorageService>>()));

        services.AddSingleton<IImageLoader>(_ => new FacebookImageLoader());
        services.AddScoped<IPlatformFetcher, FacebookFetcher>();
        services.AddScoped<IPlatformFetcher, Vieclam24hFetcher>();
        return services;
    }
}
