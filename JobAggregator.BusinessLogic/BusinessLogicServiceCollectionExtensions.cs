using Amazon.SQS;
using Amazon.S3;
using Amazon.Runtime;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.BusinessLogic.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.BusinessLogic
{
    public static class BusinessLogicServiceCollectionExtensions
    {
        public static IServiceCollection AddBusinessLogic(this IServiceCollection services)
        {
            // Đăng ký các Interface - Service nội bộ
            services.AddScoped<IJobSearchService, JobSearchService>();
            services.AddScoped<JobCatalogService>();
            services.AddScoped<IAiJobProcessorService, AiJobProcessorService>();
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
