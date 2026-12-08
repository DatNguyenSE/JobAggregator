using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.DataAccess.Data.Configurations;

internal sealed class NonJobVerdictConfiguration : IEntityTypeConfiguration<NonJobVerdict>
{
    public void Configure(EntityTypeBuilder<NonJobVerdict> builder)
    {
        builder.ToTable("NonJobVerdicts");
        builder.HasKey(v => new { v.Platform, v.ExternalId, v.ContentHash });
        builder.Property(v => v.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(v => v.ExpiresAt).HasColumnType("timestamp with time zone");
        builder.HasIndex(v => v.ExpiresAt);
    }
}
