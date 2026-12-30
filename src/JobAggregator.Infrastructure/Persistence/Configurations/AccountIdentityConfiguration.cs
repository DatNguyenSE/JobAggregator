using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class AccountIdentityConfiguration : IEntityTypeConfiguration<AccountIdentity>
{
    public void Configure(EntityTypeBuilder<AccountIdentity> builder)
    {
        builder.HasKey(x => x.CognitoSub);
        builder.Property(x => x.CognitoSub).HasMaxLength(128);
        builder.Property(x => x.Provider).HasMaxLength(20);
        builder.HasIndex(x => new { x.AppUserId, x.Provider }).IsUnique();
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AppUserId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable("AccountIdentities", t => t.HasCheckConstraint("CK_AccountIdentity_Provider", "\"Provider\" = 'Google'"));
    }
}
