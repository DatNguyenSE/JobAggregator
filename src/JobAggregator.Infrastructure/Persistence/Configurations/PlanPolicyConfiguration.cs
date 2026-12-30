using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class PlanPolicyConfiguration : IEntityTypeConfiguration<PlanPolicy>
{
    public void Configure(EntityTypeBuilder<PlanPolicy> builder)
    {
        builder.HasKey(x => x.Code);
        builder.Property(x => x.Code).HasMaxLength(20);
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.ToTable("PlanPolicies", t => {
            t.HasCheckConstraint("CK_PlanPolicy_Code", "\"Code\" IN ('Free','Pro')");
            t.HasCheckConstraint("CK_PlanPolicy_Limits", "\"FacebookGroupLimit\" BETWEEN 0 AND 1000 AND \"PostsPerRun\" BETWEEN 0 AND 500 AND \"Version\" > 0");
            t.HasCheckConstraint("CK_PlanPolicy_DailyJobs", "\"FacebookJobsPerDay\" BETWEEN 0 AND 10000 AND \"Vieclam24hJobsPerDay\" BETWEEN 0 AND 10000");
        });
        // Free never scrapes. Pro: 4 different Facebook groups a day, 20 matching jobs per run, and 100 Facebook and
        // 300 Vieclam24h jobs a day over all runs; an admin can change each of them.
        builder.HasData(
            new PlanPolicy { Code = PlanCodes.Free, FacebookGroupLimit = 0, PostsPerRun = 0, ScrapingEnabled = false },
            new PlanPolicy
            {
                Code = PlanCodes.Pro, FacebookGroupLimit = 4, PostsPerRun = 20, ScrapingEnabled = true,
                FacebookJobsPerDay = 100, Vieclam24hJobsPerDay = 300
            });
    }
}
