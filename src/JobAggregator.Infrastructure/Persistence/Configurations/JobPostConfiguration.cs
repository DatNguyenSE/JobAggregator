using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class JobPostConfiguration : IEntityTypeConfiguration<JobPost>
{
    public void Configure(EntityTypeBuilder<JobPost> builder)
    {
        builder.HasOne(j => j.FacebookGroup).WithMany()
            .HasForeignKey(j => j.FacebookGroupId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(j => new { j.FacebookGroupId, j.PostedDate, j.Id });
        builder.HasIndex(j => new { j.Platform, j.PostedDate, j.Id });
        builder.HasIndex(j => j.ExpiresAt);
        builder.Property(j => j.EmployerLogoUrl).HasMaxLength(500);
        builder.Property(j => j.ContactEmail).HasMaxLength(254);
        builder.Property(j => j.ApplySubject).HasMaxLength(300);
        builder.Property(j => j.ApplyNote).HasMaxLength(1000);
        builder.Property(j => j.ExperienceLevel).HasColumnType("varchar(20)");
        builder.Property(j => j.SeniorityLevel).HasColumnType("varchar(20)");
        builder
            .HasOne(j => j.SearchKeyword)
            .WithMany(k => k.JobPosts)
            .HasForeignKey(j => j.SearchKeywordId)
            // Removing a search profile must never remove the jobs found under it.
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasIndex(j => new { j.Platform, j.ExternalId })
            .IsUnique();
        // One spelling per source: "ViecLam24h" and "vieclam24h" must never be two different jobs.
        builder.ToTable(table => table.HasCheckConstraint("CK_JobPosts_Platform_Lowercase", Platforms.LowercaseCheckSql));
    }
}
