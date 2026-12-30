using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class ScrapeRunConfiguration : IEntityTypeConfiguration<ScrapeRun>
{
    public void Configure(EntityTypeBuilder<ScrapeRun> builder)
    {
        builder.ToTable("ScrapeRuns", table =>
        {
            table.HasCheckConstraint("CK_ScrapeRuns_Platform_Lowercase", Platforms.LowercaseCheckSql);
            table.HasCheckConstraint("CK_ScrapeRuns_Status", StatusCheckSql);
            table.HasCheckConstraint("CK_ScrapeRuns_Cost",
                "(\"ApifyCostUsd\" IS NULL OR \"ApifyCostUsd\" >= 0) AND \"ModelInputTokens\" >= 0 AND \"ModelOutputTokens\" >= 0");
        });
        builder.Property(r => r.ApifyCostUsd).HasPrecision(10, 4);
        builder.HasOne(r => r.FacebookGroup).WithMany()
            .HasForeignKey(r => r.FacebookGroupId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(r => r.StopReason).HasColumnType("varchar(30)");
        builder.Property(r => r.ReadStatsJson).HasColumnType("text");
        builder.HasIndex(r => new { r.OwnerId, r.CreatedAt });
        builder.HasIndex(r => new { r.OwnerId, r.IdempotencyKey }).IsUnique();
        // Only the runs still in progress: tiny, and what the stale sweep and "one run at a time" read.
        builder.HasIndex(r => new { r.Status, r.OwnerId }).HasDatabaseName("IX_ScrapeRuns_Active")
            .HasFilter(ActiveFilterSql);
    }

    /// <summary>Every run status (<see cref="ScrapeRunStatus"/>).</summary>
    internal static readonly string StatusCheckSql = "\"Status\" IN (" + string.Join(", ",
        new[] { ScrapeRunStatus.Pending, ScrapeRunStatus.Scraping, ScrapeRunStatus.Processing, ScrapeRunStatus.Complete,
            ScrapeRunStatus.Partial, ScrapeRunStatus.Failed }.Select(s => $"'{s}'")) + ")";

    private static readonly string ActiveFilterSql =
        "\"Status\" IN (" + string.Join(", ", ScrapeRunStatus.Active.Select(s => $"'{s}'")) + ")";
}
