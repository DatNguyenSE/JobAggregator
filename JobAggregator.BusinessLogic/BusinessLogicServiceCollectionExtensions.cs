using Amazon.SQS;
using Amazon.BedrockRuntime;
using JobAggregator.BusinessLogic.Services.Scraping;
using Amazon.S3;
using Amazon.Runtime;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.BusinessLogic.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Amazon.KeyManagementService;
using JobAggregator.BusinessLogic.Services.ApplyByEmail;

namespace JobAggregator.BusinessLogic
{
    /// <summary>One HTTP client for Google's OAuth and Gmail endpoints, reused across requests.</summary>
    internal static class GoogleHttp
    {
        public static readonly HttpClient Client = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        }) { Timeout = TimeSpan.FromSeconds(20) };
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
                try { return new AmazonKeyManagementServiceClient(Amazon.RegionEndpoint.APSoutheast1); }
                catch { return new AmazonKeyManagementServiceClient(new AnonymousAWSCredentials(), Amazon.RegionEndpoint.APSoutheast1); }
            });
            services.AddScoped<ITokenProtector, KmsTokenProtector>();
            services.AddScoped(sp => new GoogleOAuthClient(GoogleHttp.Client, sp.GetRequiredService<GmailOptions>()));
            services.AddScoped<IApplyMailSender>(_ => new GmailApplySender(GoogleHttp.Client));
            services.AddScoped<GmailConnectionService>();
            services.AddScoped<ApplyEmailService>();
            services.AddScoped<ScrapeProcessingService>();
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
            services.AddScoped<IS3StorageService, S3StorageService>();
            
            // Đăng ký AWS Clients an toàn (Tự động fallback AnonymousCredentials khi local chưa có credentials)
            services.AddSingleton<IAmazonSQS>(sp =>
            {
                try { return new AmazonSQSClient(Amazon.RegionEndpoint.APSoutheast1); }
                catch { return new AmazonSQSClient(new AnonymousAWSCredentials(), Amazon.RegionEndpoint.APSoutheast1); }
            });

            services.AddSingleton<IAmazonS3>(sp =>
            {
                try { return new AmazonS3Client(Amazon.RegionEndpoint.APSoutheast1); }
                catch { return new AmazonS3Client(new AnonymousAWSCredentials(), Amazon.RegionEndpoint.APSoutheast1); }
            });

            return services;
        }
    }
}
