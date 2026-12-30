using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.HasKey(u => u.Id);
        builder.Property(u => u.CognitoSub).IsRequired().HasMaxLength(128);
        builder.HasIndex(u => u.CognitoSub).IsUnique();
        builder.Property(u => u.Email).HasMaxLength(320);
        builder.Property(u => u.DisplayName).HasMaxLength(200);
        builder.Property(u => u.AvatarUrl).HasMaxLength(2048);
        builder.Property(u => u.Status).HasConversion<string>().HasMaxLength(20)
            .HasDefaultValue(AppUserStatus.Active);
        builder.ToTable("AppUsers", table =>
        {
            table.HasCheckConstraint("CK_AppUsers_CognitoSub_NotBlank", "btrim(\"CognitoSub\") <> ''");
            table.HasCheckConstraint("CK_AppUsers_Status", "\"Status\" IN ('Active', 'Suspended')");
        });
    }
}
