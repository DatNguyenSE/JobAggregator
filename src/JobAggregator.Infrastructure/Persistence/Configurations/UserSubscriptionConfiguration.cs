using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class UserSubscriptionConfiguration : IEntityTypeConfiguration<UserSubscription>
{
    public void Configure(EntityTypeBuilder<UserSubscription> builder)
    {
        builder.HasKey(x => x.AppUserId);
        builder.HasOne<AppUser>().WithOne().HasForeignKey<UserSubscription>(x => x.AppUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlanPolicy>().WithMany().HasForeignKey(x => x.PlanCode).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.PlanCode).HasMaxLength(20);
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.ToTable("UserSubscriptions", t => {
            t.HasCheckConstraint("CK_Subscription_Version", "\"Version\" > 0");
            t.HasCheckConstraint("CK_Subscription_Expiry", "\"PlanCode\" <> 'Pro' OR \"ExpiresAt\" IS NOT NULL");
        });
    }
}
