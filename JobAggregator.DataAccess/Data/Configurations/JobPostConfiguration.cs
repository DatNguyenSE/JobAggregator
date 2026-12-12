using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.DataAccess.Data.Configurations;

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
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasIndex(j => new { j.Platform, j.ExternalId })
            .IsUnique();
    }
}
