using Amazon.SQS;
using Amazon.BedrockRuntime;
using JobAggregator.BusinessLogic.Services.Scraping;
using Amazon.S3;
using Amazon.Runtime;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.BusinessLogic.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Amazon.KeyManagementService;
using Amazon.Scheduler;
using JobAggregator.BusinessLogic.Services.ApplyByEmail;
using JobAggregator.BusinessLogic.Networking;

namespace JobAggregator.BusinessLogic
{
    /// <summary>One HTTP client for Google's OAuth and Gmail endpoints, reused across requests.</summary>
    internal static class GoogleHttp
    {
        public static readonly HttpClient Client = new(Ipv6Egress.CreateHandler(allowAutoRedirect: false))
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    public static class BusinessLogicServiceCollectionExtensions
    {
        public static IServiceCollection AddBusinessLogic(this IServiceCollection services)
        {
            // Đăng ký các Interface - Service nội bộ
            services.AddScoped<IJobSearchService, JobSearchService>();
            services.AddScoped<JobCatalogService>();
            services.AddScoped<JobUserStatusService>();

            // Apply by email: CV, cover letter, Gmail permission and sending. GmailOptions comes from the host.
            services.AddScoped<ICvStorage, S3CvStorage>();
            services.AddScoped<CvService>();
            services.AddScoped<ApplyTemplateService>();
            services.AddSingleton<IAmazonKeyManagementService>(_ =>
            {
                // KMS has IPv6 only on its dual-stack endpoint (Ipv6Egress, prod VPC).
                var config = Ipv6Egress.Apply(new AmazonKeyManagementServiceConfig { RegionEndpoint = Amazon.RegionEndpoint.APSoutheast1 }, dualStack: true);
                try { return new AmazonKeyManagementServiceClient(config); }
                catch { return new AmazonKeyManagementServiceClient(new AnonymousAWSCredentials(), config); }
            });
            services.AddScoped<ITokenProtector, KmsTokenProtector>();
            services.AddScoped(sp => new GoogleOAuthClient(GoogleHttp.Client, sp.GetRequiredService<GmailOptions>()));
            services.AddScoped<IApplyMailSender>(_ => new GmailApplySender(GoogleHttp.Client));
            services.AddScoped<GmailConnectionService>();
            services.AddScoped<ApplyEmailService>();
            services.AddScoped<ScrapeProcessingService>();
            // One shared stale-run sweep schedule, moved an hour later by every new run (StaleRunSweepSchedule).
            services.AddSingleton<IAmazonScheduler>(_ =>
            {
                // EventBridge Scheduler has IPv6 only on its dual-stack endpoint (Ipv6Egress, prod VPC).
                var config = Ipv6Egress.Apply(new AmazonSchedulerConfig { RegionEndpoint = Amazon.RegionEndpoint.APSoutheast1 }, dualStack: true);
                try { return new AmazonSchedulerClient(config); }
                catch { return new AmazonSchedulerClient(new AnonymousAWSCredentials(), config); }
            });
            services.AddSingleton(_ => SweepScheduleSettings.From(Environment.GetEnvironmentVariable));
            services.AddSingleton<IStaleRunSweepSchedule, StaleRunSweepSchedule>();
            services.AddKeyedScoped<IScrapeWorkflow, FacebookScrapeWorkflow>("facebook");
            services.AddKeyedScoped<IScrapeWorkflow, Vieclam24hScrapeWorkflow>("vieclam24h");
            services.AddScoped<ScrapeCatalogWriter>();
            services.AddScoped<LegacyScrapeNormalizer>();
            services.AddSingleton<IAmazonBedrockRuntime>(_ =>
            {
                try { return new AmazonBedrockRuntimeClient(Amazon.RegionEndpoint.APSoutheast1); }
                catch { return new AmazonBedrockRuntimeClient(new AnonymousAWSCredentials(), Amazon.RegionEndpoint.APSoutheast1); }
            });
            services.AddScoped<IDataFetcherService, DataFetcherService>();
            services.AddFetchServices();

            return services;
        }

        /// <summary>
        /// Everything the fetch step needs and nothing that touches the database: the AWS clients, storage and the
        /// platform fetchers. DataFetcherFunction runs on this alone, so it can stay outside the VPC.
        /// </summary>
        public static IServiceCollection AddFetchServices(this IServiceCollection services)
        {
            // Đăng ký AWS Clients an toàn (Tự động fallback AnonymousCredentials khi local chưa có credentials)
            services.AddSingleton<IAmazonSQS>(sp =>
            {
                // SQS has IPv6 only on its dual-stack endpoint (Ipv6Egress, prod VPC).
                var config = Ipv6Egress.Apply(new AmazonSQSConfig { RegionEndpoint = Amazon.RegionEndpoint.APSoutheast1 }, dualStack: true);
                try { return new AmazonSQSClient(config); }
                catch { return new AmazonSQSClient(new AnonymousAWSCredentials(), config); }
            });

            services.AddSingleton<IAmazonS3>(sp =>
            {
                // IPv4 on purpose: in the VPC, S3 goes through the free gateway endpoint.
                var config = Ipv6Egress.Apply(new AmazonS3Config { RegionEndpoint = Amazon.RegionEndpoint.APSoutheast1 });
                try { return new AmazonS3Client(config); }
                catch { return new AmazonS3Client(new AnonymousAWSCredentials(), config); }
            });

            services.AddScoped<IS3StorageService, S3StorageService>();
            services.AddScoped<IPlatformFetcher, FacebookFetcher>();
            services.AddScoped<IPlatformFetcher, Vieclam24hFetcher>();
            services.AddScoped<IScrapeFetchService, ScrapeFetchService>();
            return services;
        }
    }
}
