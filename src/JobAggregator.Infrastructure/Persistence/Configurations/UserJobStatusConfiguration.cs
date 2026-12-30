using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class UserJobStatusConfiguration : IEntityTypeConfiguration<UserJobStatus>
{
    public void Configure(EntityTypeBuilder<UserJobStatus> builder)
    {
        builder.HasKey(row => new { row.AppUserId, row.JobPostId });
        builder.Property(row => row.Status).HasMaxLength(16).IsRequired();
        builder.HasIndex(row => new { row.JobPostId });
        builder.ToTable(table => table.HasCheckConstraint("CK_UserJobStatuses_Status",
            "\"Status\" IN ('applied', 'rejected')"));
        builder.HasOne<AppUser>().WithMany().HasForeignKey(row => row.AppUserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<JobPost>().WithMany().HasForeignKey(row => row.JobPostId).OnDelete(DeleteBehavior.Cascade);
    }
}
