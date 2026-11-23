using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.DataAccess.Data.Configurations;

internal sealed class FacebookGroupConfiguration : IEntityTypeConfiguration<FacebookGroup>
{
    public void Configure(EntityTypeBuilder<FacebookGroup> builder)
    {
        builder.HasIndex(g => g.CanonicalUrl).IsUnique();
        builder.HasIndex(g => g.ExternalGroupId).IsUnique();
    }
}
