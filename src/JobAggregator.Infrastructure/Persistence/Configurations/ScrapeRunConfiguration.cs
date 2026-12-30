using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class ScrapeRunConfiguration : IEntityTypeConfiguration<ScrapeRun>
{
    public void Configure(EntityTypeBuilder<ScrapeRun> builder)
    {
        builder.ToTable("ScrapeRuns", table =>
            table.HasCheckConstraint("CK_ScrapeRuns_Platform_Lowercase", Platforms.LowercaseCheckSql));
        builder.HasOne(r => r.FacebookGroup).WithMany()
            .HasForeignKey(r => r.FacebookGroupId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(r => r.StopReason).HasColumnType("varchar(30)");
        builder.Property(r => r.ReadStatsJson).HasColumnType("text");
        builder.HasIndex(r => new { r.OwnerId, r.CreatedAt });
        builder.HasIndex(r => new { r.OwnerId, r.IdempotencyKey }).IsUnique();
        builder.HasIndex(r => new { r.ScopeKey, r.CreatedAt });
    }
}
