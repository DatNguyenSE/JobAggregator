using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace JobAggregator.DataAccess
{
    public static class DataAccessServiceCollectionExtensions
    {
        public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
        {
            // On AWS the connection string is built from the DB_SECRET_ARN secret when the function starts
            // (Presentation RuntimeSecrets). Locally it comes from appsettings, user-secrets or DB_CONNECTION_STRING.
            var connectionString = configuration["DB_CONNECTION_STRING"]
                                   ?? Environment.GetEnvironmentVariable("DB_CONNECTION_STRING")
                                   ?? configuration.GetConnectionString("DefaultConnection");

            services.AddDbContext<AppDbContext>(options =>
                options.UseNpgsql(connectionString));

            // Đăng ký DI cho Repository
            services.AddScoped<IJobRepository, JobRepository>();

            return services;
        }
    }
}
