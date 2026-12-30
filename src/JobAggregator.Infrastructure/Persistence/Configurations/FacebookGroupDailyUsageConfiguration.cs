using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class FacebookGroupDailyUsageConfiguration : IEntityTypeConfiguration<FacebookGroupDailyUsage>
{
    public void Configure(EntityTypeBuilder<FacebookGroupDailyUsage> builder)
    {
        builder.ToTable("FacebookGroupDailyUsages");
        builder.HasKey(x => new { x.AppUserId, x.UsageDay, x.FacebookGroupId });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AppUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FacebookGroup>().WithMany().HasForeignKey(x => x.FacebookGroupId).OnDelete(DeleteBehavior.Restrict);
    }
}
