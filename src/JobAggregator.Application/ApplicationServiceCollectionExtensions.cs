using JobAggregator.Application.Accounts;
using JobAggregator.Application.Admin;
using JobAggregator.Application.ApplyByEmail;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Scraping;
using JobAggregator.Application.Scraping.Fetching;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.Application;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Every use case of the app, each registered by its interface: the API and the workers depend on the
    /// interfaces only. Their ports (the repositories and the unit of work, the queues, storage, the model, the
    /// scrape sources, Google) are registered by the Infrastructure project (<c>AddInfrastructure</c>); the account
    /// services also need <c>IIdentityDirectory</c> and <c>ILoginProofValidator</c>, which only the API registers.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Scrape runs, their history, the Facebook groups, and the job catalog.
        services.AddScoped<IScrapeRunService, ScrapeRunService>();
        services.AddScoped<IScrapeRunFinisher, ScrapeRunFinisher>();
        services.AddScoped<IScrapeHistoryService, ScrapeHistoryService>();
        services.AddScoped<IFacebookGroupService, FacebookGroupService>();
        services.AddScoped<IJobSearchService, JobSearchService>();
        services.AddScoped<IJobUserStatusService, JobUserStatusService>();

        // Shared reads kept for a short while (CatalogCache). No distributed cache is registered, so HybridCache
        // keeps them in the memory of this process only.
        services.AddHybridCache();
        services.AddSingleton<ICatalogCache, CatalogCache>();

        // Accounts and administration.
        services.AddScoped<IAccountAccessService, AccountAccessService>();
        services.AddScoped<ICurrentAccountService, CurrentAccountService>();
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IAccountLinkService, AccountLinkService>();
        services.AddScoped<IdentityStatusSync>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<IAdminOverviewService, AdminOverviewService>();
        services.AddScoped<IPlanPolicyService, PlanPolicyService>();
        services.AddScoped<ICatalogSettingsService, CatalogSettingsService>();

        // Apply by email: CV, cover letter, Gmail permission and sending.
        services.AddScoped<ICvService, CvService>();
        services.AddScoped<IApplyTemplateService, ApplyTemplateService>();
        services.AddScoped<IGmailConnectionService, GmailConnectionService>();
        services.AddScoped<IApplyEmailService, ApplyEmailService>();

        // Scrape processing: one workflow per platform, keyed by ScrapeRun.Platform.
        services.AddScoped<IScrapeProcessingService, ScrapeProcessingService>();
        services.AddKeyedScoped<IScrapeWorkflow, FacebookScrapeWorkflow>(Platforms.Facebook);
        services.AddKeyedScoped<IScrapeWorkflow, Vieclam24hScrapeWorkflow>(Platforms.Vieclam24h);
        services.AddScoped<ScrapeCatalogWriter>();
        services.AddScoped<LegacyScrapeNormalizer>();

        services.AddScoped<IDataFetcherService, DataFetcherService>();
        services.AddApplicationFetchServices();
        return services;
    }

    /// <summary>
    /// The fetch step, which never touches the database. DataFetcherFunction runs on this and the fetch ports of
    /// Infrastructure (<c>AddFetchInfrastructure</c>) alone, so it can stay outside the VPC.
    /// </summary>
    public static IServiceCollection AddApplicationFetchServices(this IServiceCollection services)
    {
        services.AddScoped<IScrapeFetchService, ScrapeFetchService>();
        return services;
    }
}
