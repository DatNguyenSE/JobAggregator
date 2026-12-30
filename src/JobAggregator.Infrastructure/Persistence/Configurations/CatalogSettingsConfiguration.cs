using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal sealed class CatalogSettingsConfiguration : IEntityTypeConfiguration<CatalogSettings>
{
    public void Configure(EntityTypeBuilder<CatalogSettings> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.ToTable("CatalogSettings", t =>
        {
            t.HasCheckConstraint("CK_CatalogSettings_Singleton", "\"Id\" = 1");
            t.HasCheckConstraint("CK_CatalogSettings_Limits",
                "\"DefaultExpiryDays\" BETWEEN 1 AND 365 AND \"MaxPostAgeDays\" BETWEEN 1 AND 365 AND \"Version\" > 0");
        });
        builder.Property(x => x.MaxPostAgeDays).HasDefaultValue(CatalogSettings.DefaultMaxPostAgeDaysValue);
        builder.HasData(new CatalogSettings
        {
            Id = CatalogSettings.SingletonId,
            DefaultExpiryDays = CatalogSettings.DefaultExpiryDaysValue,
            MaxPostAgeDays = CatalogSettings.DefaultMaxPostAgeDaysValue,
            Version = 1,
            UpdatedAt = new DateTime(2026, 11, 27, 0, 0, 0, DateTimeKind.Utc)
        });
    }
}
