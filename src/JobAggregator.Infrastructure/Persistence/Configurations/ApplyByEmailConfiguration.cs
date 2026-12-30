using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence.Configurations;

internal static class ApplyByEmailConfiguration
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<UserCv>(cv =>
        {
            cv.HasKey(row => row.AppUserId);
            cv.Property(row => row.FileName).HasMaxLength(200).IsRequired();
            cv.Property(row => row.S3Key).HasMaxLength(300).IsRequired();
            cv.HasOne<AppUser>().WithOne().HasForeignKey<UserCv>(row => row.AppUserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<UserApplyTemplate>(template =>
        {
            template.HasKey(row => row.AppUserId);
            template.Property(row => row.Body).HasMaxLength(5000).IsRequired();
            template.HasOne<AppUser>().WithOne().HasForeignKey<UserApplyTemplate>(row => row.AppUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<UserGmailConnection>(gmail =>
        {
            gmail.HasKey(row => row.AppUserId);
            gmail.Property(row => row.GoogleEmail).HasMaxLength(254).IsRequired();
            gmail.Property(row => row.EncryptedRefreshToken).IsRequired();
            gmail.HasOne<AppUser>().WithOne().HasForeignKey<UserGmailConnection>(row => row.AppUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<GmailOAuthState>(state =>
        {
            state.HasKey(row => row.State);
            state.Property(row => row.State).HasMaxLength(64);
            state.Property(row => row.CodeVerifier).HasMaxLength(128).IsRequired();
            state.HasIndex(row => row.ExpiresAt);
            state.HasOne<AppUser>().WithMany().HasForeignKey(row => row.AppUserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<ApplicationEmail>(mail =>
        {
            mail.HasKey(row => row.Id);
            mail.Property(row => row.ToEmail).HasMaxLength(254).IsRequired();
            mail.Property(row => row.Subject).HasMaxLength(300).IsRequired();
            mail.Property(row => row.GmailMessageId).HasMaxLength(100);
            mail.Property(row => row.Status).HasMaxLength(16).IsRequired();
            mail.HasIndex(row => new { row.AppUserId, row.CreatedAt });
            mail.HasOne<AppUser>().WithMany().HasForeignKey(row => row.AppUserId).OnDelete(DeleteBehavior.Cascade);
            mail.HasOne<JobPost>().WithMany().HasForeignKey(row => row.JobPostId).OnDelete(DeleteBehavior.SetNull);
        });
    }
}
