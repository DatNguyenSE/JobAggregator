using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class NonJobVerdictConfiguration : IEntityTypeConfiguration<NonJobVerdict>
{
    public void Configure(EntityTypeBuilder<NonJobVerdict> builder)
    {
        builder.ToTable("NonJobVerdicts", table =>
            table.HasCheckConstraint("CK_NonJobVerdicts_Platform_Lowercase", Platforms.LowercaseCheckSql));
        builder.HasKey(v => new { v.Platform, v.ExternalId, v.ContentHash });
        builder.Property(v => v.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(v => v.ExpiresAt).HasColumnType("timestamp with time zone");
        builder.HasIndex(v => v.ExpiresAt);
    }
}
