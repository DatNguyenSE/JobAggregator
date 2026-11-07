using Microsoft.EntityFrameworkCore;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.DataAccess.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<AccountIdentity> AccountIdentities { get; set; }
        public DbSet<AccountLinkRequest> AccountLinkRequests { get; set; }
        public DbSet<UserFacebookGroup> UserFacebookGroups { get; set; }
        public DbSet<UserSubscription> UserSubscriptions { get; set; }
        public DbSet<PlanPolicy> PlanPolicies { get; set; }
        public DbSet<AdminAudit> AdminAudits { get; set; }
        public DbSet<AppUser> AppUsers { get; set; }
        public DbSet<FacebookGroup> FacebookGroups { get; set; }
        public DbSet<SearchKeyword> SearchKeywords { get; set; }
        public DbSet<JobSearchRequest> JobSearchRequests { get; set; }
        public DbSet<JobPost> JobPosts { get; set; }
        public DbSet<JobLocation> JobLocations { get; set; }
        public DbSet<WebSocketConnection> WebSocketConnections { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<AccountIdentity>(b => {
                b.HasKey(x => x.CognitoSub);
                b.Property(x => x.CognitoSub).HasMaxLength(128);
                b.Property(x => x.Provider).HasMaxLength(20);
                b.HasIndex(x => new { x.AppUserId, x.Provider }).IsUnique();
                b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AppUserId).OnDelete(DeleteBehavior.Restrict);
                b.ToTable("AccountIdentities", t => t.HasCheckConstraint("CK_AccountIdentity_Provider", "\"Provider\" = 'Google'"));
            });
            modelBuilder.Entity<AccountLinkRequest>(b => {
                b.HasKey(x => x.TicketHash);
                b.Property(x => x.TicketHash).HasMaxLength(64);
                b.Property(x => x.CompletedBySub).HasMaxLength(128);
                b.HasIndex(x => x.ExpiresAt);
                b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AppUserId).OnDelete(DeleteBehavior.Restrict);
                b.ToTable("AccountLinkRequests", t => t.HasCheckConstraint("CK_AccountLinkRequest_Expiry", "\"ExpiresAt\" > \"CreatedAt\""));
            });
            modelBuilder.Entity<UserFacebookGroup>(g => {
                g.HasKey(x => new {x.AppUserId,x.UsageDay,x.FacebookGroupId});
                g.HasOne<AppUser>().WithMany().HasForeignKey(x=>x.AppUserId).OnDelete(DeleteBehavior.Restrict);
                g.HasOne<FacebookGroup>().WithMany().HasForeignKey(x=>x.FacebookGroupId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<PlanPolicy>(p =>
            {
                p.HasKey(x => x.Code);
                p.Property(x => x.Code).HasMaxLength(20);
                p.Property(x => x.Version).IsConcurrencyToken();
                p.ToTable("PlanPolicies", t => {
                    t.HasCheckConstraint("CK_PlanPolicy_Code", "\"Code\" IN ('Free','Pro')");
                    t.HasCheckConstraint("CK_PlanPolicy_Limits", "\"FacebookGroupLimit\" BETWEEN 0 AND 1000 AND \"PostsPerRun\" BETWEEN 0 AND 500 AND \"Version\" > 0");
                });
                p.HasData(new PlanPolicy { Code="Free", FacebookGroupLimit=0, PostsPerRun=0, ScrapingEnabled=false },
                    new PlanPolicy { Code="Pro", FacebookGroupLimit=4, PostsPerRun=20, ScrapingEnabled=true });
            });
            modelBuilder.Entity<UserSubscription>(s =>
            {
                s.HasKey(x => x.AppUserId);
                s.HasOne<AppUser>().WithOne().HasForeignKey<UserSubscription>(x => x.AppUserId).OnDelete(DeleteBehavior.Restrict);
                s.HasOne<PlanPolicy>().WithMany().HasForeignKey(x => x.PlanCode).OnDelete(DeleteBehavior.Restrict);
                s.Property(x => x.PlanCode).HasMaxLength(20);
                s.Property(x => x.Version).IsConcurrencyToken();
                s.ToTable("UserSubscriptions", t => {
                    t.HasCheckConstraint("CK_Subscription_Version", "\"Version\" > 0");
                    t.HasCheckConstraint("CK_Subscription_Expiry", "\"PlanCode\" <> 'Pro' OR \"ExpiresAt\" IS NOT NULL");
                });
            });
            modelBuilder.Entity<AdminAudit>(a =>
            {
                a.HasKey(x => x.Id);
                a.Property(x => x.ActorSub).HasMaxLength(128);
                a.Property(x => x.Action).HasMaxLength(80);
                a.Property(x => x.Target).HasMaxLength(128);
                a.Property(x => x.Reason).HasMaxLength(500);
                a.HasIndex(x => x.CreatedAt);
            });
            modelBuilder.Entity<AppUser>(user =>
            {
                user.HasKey(u => u.Id);
                user.Property(u => u.CognitoSub).IsRequired().HasMaxLength(128);
                user.HasIndex(u => u.CognitoSub).IsUnique();
                user.Property(u => u.DisplayName).HasMaxLength(200);
                user.Property(u => u.AvatarUrl).HasMaxLength(2048);
                user.Property(u => u.Status).HasConversion<string>().HasMaxLength(20)
                    .HasDefaultValue(AppUserStatus.Active);
                user.ToTable("AppUsers", table =>
                {
                    table.HasCheckConstraint("CK_AppUsers_CognitoSub_NotBlank", "btrim(\"CognitoSub\") <> ''");
                    table.HasCheckConstraint("CK_AppUsers_Status", "\"Status\" IN ('Active', 'Suspended')");
                });
            });
            // Retain the existing request table for a non-destructive upgrade; it now holds shared scrape runs.
            modelBuilder.Entity<FacebookGroup>().HasIndex(g => g.CanonicalUrl).IsUnique();
            modelBuilder.Entity<FacebookGroup>().HasIndex(g => g.ExternalGroupId).IsUnique();
            modelBuilder.Entity<JobPost>().HasOne(j => j.FacebookGroup).WithMany()
                .HasForeignKey(j => j.FacebookGroupId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<JobPost>().HasIndex(j => new { j.FacebookGroupId, j.PostedDate, j.Id });
            modelBuilder.Entity<JobPost>().HasIndex(j => new { j.Platform, j.PostedDate, j.Id });
            modelBuilder.Entity<JobSearchRequest>().HasOne(r => r.FacebookGroup).WithMany()
                .HasForeignKey(r => r.FacebookGroupId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<JobSearchRequest>().HasIndex(r => new { r.OwnerId, r.CreatedAt });
            modelBuilder.Entity<JobSearchRequest>().HasIndex(r => new { r.OwnerId, r.IdempotencyKey }).IsUnique();
            modelBuilder.Entity<JobSearchRequest>().HasIndex(r => new { r.ScopeKey, r.CreatedAt });

            // Cấu hình bảng WebSocketConnections
            modelBuilder.Entity<WebSocketConnection>()
                .HasKey(w => w.ConnectionId); // Dùng ConnectionId làm khóa chính luôn cho nhanh

            modelBuilder.Entity<JobPost>()
                .HasOne(j => j.SearchKeyword)
                .WithMany(k => k.JobPosts)
                .HasForeignKey(j => j.SearchKeywordId)
                .OnDelete(DeleteBehavior.Cascade);
                
            modelBuilder.Entity<JobLocation>()
                .HasOne(l => l.JobPost)
                .WithMany(j => j.Locations)
                .HasForeignKey(l => l.JobPostId)
                .OnDelete(DeleteBehavior.Cascade);
                
            modelBuilder.Entity<JobLocation>()
                .HasIndex(l => new { l.Province, l.District });

            // Cấu hình Unique Constraint để chống trùng lặp dựa vào Platform và ExternalId
            modelBuilder.Entity<JobPost>()
                .HasIndex(j => new { j.Platform, j.ExternalId })
                .IsUnique();
        }
    }
}
