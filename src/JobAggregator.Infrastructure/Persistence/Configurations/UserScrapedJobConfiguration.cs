using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class UserScrapedJobConfiguration : IEntityTypeConfiguration<UserScrapedJob>
{
    public void Configure(EntityTypeBuilder<UserScrapedJob> builder)
    {
        builder.HasKey(link => new { link.AppUserId, link.JobPostId });
        builder.HasIndex(link => new { link.AppUserId, link.LastSeenAt, link.JobPostId });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(link => link.AppUserId);
        builder.HasOne<JobPost>().WithMany().HasForeignKey(link => link.JobPostId);
        builder.HasOne<ScrapeRun>().WithMany().HasForeignKey(link => link.FirstScrapeRunId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ScrapeRun>().WithMany().HasForeignKey(link => link.LastScrapeRunId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
