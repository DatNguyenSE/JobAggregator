using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class JobLocationConfiguration : IEntityTypeConfiguration<JobLocation>
{
    public void Configure(EntityTypeBuilder<JobLocation> builder)
    {
        builder.HasKey(location => location.Id);
        builder.Property(location => location.Province).HasMaxLength(100);
        builder.Property(location => location.District).HasMaxLength(100);
        builder
            .HasOne(l => l.JobPost)
            .WithMany(j => j.Locations)
            .HasForeignKey(l => l.JobPostId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasIndex(l => new { l.Province, l.District });
    }
}
