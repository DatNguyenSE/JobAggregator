using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>Configuration key (and environment variable) that holds a complete connection string.</summary>
    public const string ConnectionStringKey = "DB_CONNECTION_STRING";

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        // On AWS the connection string is built from the DB_SECRET_ARN secret when the function starts
        // (Presentation RuntimeSecrets). Locally it comes from appsettings, user-secrets or DB_CONNECTION_STRING.
        var connectionString = configuration[ConnectionStringKey]
                               ?? Environment.GetEnvironmentVariable(ConnectionStringKey)
                               ?? configuration.GetConnectionString("DefaultConnection");
        return services.AddPersistence(connectionString);
    }

    /// <summary>The database context, the unit of work and the repositories, on one PostgreSQL connection string.</summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        // One context per scope: the unit of work and every repository of that scope share it, so what the
        // repositories track is saved together by IUnitOfWork.SaveChangesAsync.
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IPlanPolicyRepository, PlanPolicyRepository>();
        services.AddScoped<ICatalogSettingsRepository, CatalogSettingsRepository>();
        services.AddScoped<IAdminAuditRepository, AdminAuditRepository>();
        services.AddScoped<IScrapeRunRepository, ScrapeRunRepository>();
        services.AddScoped<IScrapeQuotaRepository, ScrapeQuotaRepository>();
        services.AddScoped<IFacebookGroupRepository, FacebookGroupRepository>();
        services.AddScoped<IJobPostRepository, JobPostRepository>();
        services.AddScoped<INonJobVerdictRepository, NonJobVerdictRepository>();
        services.AddScoped<IUserJobRepository, UserJobRepository>();
        services.AddScoped<ICvRepository, CvRepository>();
        services.AddScoped<IApplyTemplateRepository, ApplyTemplateRepository>();
        services.AddScoped<IGmailConnectionRepository, GmailConnectionRepository>();
        services.AddScoped<IApplicationEmailRepository, ApplicationEmailRepository>();
        return services;
    }
}
