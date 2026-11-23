using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.DataAccess.Data.Configurations;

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
        });
        builder.HasData(new PlanPolicy { Code="Free", FacebookGroupLimit=0, PostsPerRun=0, ScrapingEnabled=false },
            new PlanPolicy { Code="Pro", FacebookGroupLimit=4, PostsPerRun=20, ScrapingEnabled=true });
    }
}
