using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class IdentitySyncStateConfiguration : IEntityTypeConfiguration<IdentitySyncState>
{
    public void Configure(EntityTypeBuilder<IdentitySyncState> builder)
    {
        builder.HasKey(x => x.CognitoSub);
        builder.Property(x => x.CognitoSub).HasMaxLength(128);
        builder.Property(x => x.DesiredStatus).HasMaxLength(20);
        builder.Property(x => x.ErrorCode).HasMaxLength(100);
        builder.Property(x => x.Message).HasMaxLength(500);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(x => x.AppUserId);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AppUserId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable("IdentitySyncStates", t =>
            t.HasCheckConstraint("CK_IdentitySyncState_Status", "\"Status\" IN ('Synced', 'Failed')"));
    }
}
