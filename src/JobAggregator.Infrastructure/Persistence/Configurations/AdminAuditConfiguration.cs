using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class AdminAuditConfiguration : IEntityTypeConfiguration<AdminAudit>
{
    public void Configure(EntityTypeBuilder<AdminAudit> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ActorSub).HasMaxLength(128);
        builder.Property(x => x.Action).HasMaxLength(80);
        builder.Property(x => x.Target).HasMaxLength(128);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => x.CreatedAt);
    }
}
