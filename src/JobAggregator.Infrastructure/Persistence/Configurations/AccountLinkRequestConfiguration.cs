using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class AccountLinkRequestConfiguration : IEntityTypeConfiguration<AccountLinkRequest>
{
    public void Configure(EntityTypeBuilder<AccountLinkRequest> builder)
    {
        builder.HasKey(x => x.TicketHash);
        builder.Property(x => x.TicketHash).HasMaxLength(64);
        builder.Property(x => x.CompletedBySub).HasMaxLength(128);
        builder.HasIndex(x => x.ExpiresAt);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AppUserId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable("AccountLinkRequests", t => t.HasCheckConstraint("CK_AccountLinkRequest_Expiry", "\"ExpiresAt\" > \"CreatedAt\""));
    }
}
