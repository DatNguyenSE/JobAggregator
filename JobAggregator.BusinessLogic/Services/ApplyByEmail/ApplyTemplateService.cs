using JobAggregator.DataAccess.Data;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.BusinessLogic.Services.ApplyByEmail;

/// <summary>The account's cover letter template. Saving an empty text removes it.</summary>
public sealed class ApplyTemplateService(AppDbContext db)
{
    public const int MaxLength = 5000;

    public Task<string?> GetAsync(Guid accountId, CancellationToken ct = default) =>
        db.UserApplyTemplates.AsNoTracking().Where(t => t.AppUserId == accountId).Select(t => t.Body).SingleOrDefaultAsync(ct);

    /// <summary>Saves the template; false when it is too long.</summary>
    public async Task<bool> SaveAsync(Guid accountId, string? body, CancellationToken ct = default)
    {
        var text = (body ?? "").Replace("\0", "").Replace("\r\n", "\n").Trim();
        if (text.Length > MaxLength) return false;
        if (text.Length == 0)
        {
            await db.UserApplyTemplates.Where(t => t.AppUserId == accountId).ExecuteDeleteAsync(ct);
            return true;
        }
        var now = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserApplyTemplates" ("AppUserId", "Body", "UpdatedAt") VALUES ({accountId}, {text}, {now})
            ON CONFLICT ("AppUserId") DO UPDATE SET "Body" = EXCLUDED."Body", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);
        return true;
    }
}
