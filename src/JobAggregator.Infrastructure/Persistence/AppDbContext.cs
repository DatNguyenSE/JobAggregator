using JobAggregator.Domain.Entities;
using JobAggregator.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence;

/// <summary>
/// The EF Core model on PostgreSQL. Only Infrastructure sees it: the repositories query it, and
/// <see cref="EfUnitOfWork"/> saves what they changed, once per use case.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AccountIdentity> AccountIdentities => Set<AccountIdentity>();
    public DbSet<AccountLinkRequest> AccountLinkRequests => Set<AccountLinkRequest>();
    public DbSet<FacebookGroupDailyUsage> FacebookGroupDailyUsages => Set<FacebookGroupDailyUsage>();
    public DbSet<UserSubscription> UserSubscriptions => Set<UserSubscription>();
    public DbSet<PlanPolicy> PlanPolicies => Set<PlanPolicy>();
    public DbSet<AdminAudit> AdminAudits => Set<AdminAudit>();
    public DbSet<CatalogSettings> CatalogSettings => Set<CatalogSettings>();
    public DbSet<IdentitySyncState> IdentitySyncStates => Set<IdentitySyncState>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<FacebookGroup> FacebookGroups => Set<FacebookGroup>();
    public DbSet<SearchKeyword> SearchKeywords => Set<SearchKeyword>();
    public DbSet<ScrapeRun> ScrapeRuns => Set<ScrapeRun>();
    public DbSet<JobPost> JobPosts => Set<JobPost>();
    public DbSet<UserScrapedJob> UserScrapedJobs => Set<UserScrapedJob>();
    public DbSet<UserJobStatus> UserJobStatuses => Set<UserJobStatus>();
    public DbSet<UserCv> UserCvs => Set<UserCv>();
    public DbSet<UserApplyTemplate> UserApplyTemplates => Set<UserApplyTemplate>();
    public DbSet<UserGmailConnection> UserGmailConnections => Set<UserGmailConnection>();
    public DbSet<GmailOAuthState> GmailOAuthStates => Set<GmailOAuthState>();
    public DbSet<ApplicationEmail> ApplicationEmails => Set<ApplicationEmail>();
    public DbSet<JobLocation> JobLocations => Set<JobLocation>();
    public DbSet<NonJobVerdict> NonJobVerdicts => Set<NonJobVerdict>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new AccountIdentityConfiguration());
        modelBuilder.ApplyConfiguration(new AccountLinkRequestConfiguration());
        modelBuilder.ApplyConfiguration(new FacebookGroupDailyUsageConfiguration());
        modelBuilder.ApplyConfiguration(new PlanPolicyConfiguration());
        modelBuilder.ApplyConfiguration(new UserSubscriptionConfiguration());
        modelBuilder.ApplyConfiguration(new AdminAuditConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogSettingsConfiguration());
        modelBuilder.ApplyConfiguration(new IdentitySyncStateConfiguration());
        modelBuilder.ApplyConfiguration(new AppUserConfiguration());
        modelBuilder.Entity<UserProfile>(profile =>
        {
            profile.HasKey(row => row.AppUserId);
            profile.HasOne<AppUser>().WithOne().HasForeignKey<UserProfile>(row => row.AppUserId);
            profile.Property(row => row.FullName).HasMaxLength(100);
        });
        modelBuilder.ApplyConfiguration(new FacebookGroupConfiguration());
        modelBuilder.ApplyConfiguration(new JobPostConfiguration());
        modelBuilder.ApplyConfiguration(new UserScrapedJobConfiguration());
        modelBuilder.ApplyConfiguration(new UserJobStatusConfiguration());
        ApplyByEmailConfiguration.Configure(modelBuilder);
        modelBuilder.ApplyConfiguration(new ScrapeRunConfiguration());
        modelBuilder.ApplyConfiguration(new JobLocationConfiguration());
        modelBuilder.ApplyConfiguration(new NonJobVerdictConfiguration());
    }
}
