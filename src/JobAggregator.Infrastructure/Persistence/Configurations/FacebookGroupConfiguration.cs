using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class FacebookGroupConfiguration : IEntityTypeConfiguration<FacebookGroup>
{
    public void Configure(EntityTypeBuilder<FacebookGroup> builder)
    {
        builder.HasIndex(g => g.CanonicalUrl).IsUnique();
        builder.HasIndex(g => g.ExternalGroupId).IsUnique();
        builder.Property(g => g.Province).HasMaxLength(100);
        builder.HasIndex(g => g.Province);
    }
}
