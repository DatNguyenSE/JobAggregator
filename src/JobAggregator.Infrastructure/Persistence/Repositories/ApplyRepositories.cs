using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="ICvRepository"/>.</summary>
public sealed class CvRepository(AppDbContext db) : ICvRepository
{
    public Task<UserCv?> FindAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserCvs.AsNoTracking().SingleOrDefaultAsync(cv => cv.AppUserId == appUserId, ct);

    public Task SaveAsync(UserCv cv, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserCvs" ("AppUserId", "FileName", "S3Key", "SizeBytes", "UploadedAt")
            VALUES ({cv.AppUserId}, {cv.FileName}, {cv.S3Key}, {cv.SizeBytes}, {cv.UploadedAt})
            ON CONFLICT ("AppUserId") DO UPDATE SET
                "FileName" = EXCLUDED."FileName", "S3Key" = EXCLUDED."S3Key",
                "SizeBytes" = EXCLUDED."SizeBytes", "UploadedAt" = EXCLUDED."UploadedAt"
            """, ct);
}

/// <summary>EF Core implementation of <see cref="IApplyTemplateRepository"/>.</summary>
public sealed class ApplyTemplateRepository(AppDbContext db) : IApplyTemplateRepository
{
    public Task<string?> FindBodyAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserApplyTemplates.AsNoTracking().Where(t => t.AppUserId == appUserId).Select(t => t.Body).SingleOrDefaultAsync(ct);

    public Task SaveAsync(Guid appUserId, string body, DateTime now, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserApplyTemplates" ("AppUserId", "Body", "UpdatedAt") VALUES ({appUserId}, {body}, {now})
            ON CONFLICT ("AppUserId") DO UPDATE SET "Body" = EXCLUDED."Body", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);

    public Task DeleteAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserApplyTemplates.Where(t => t.AppUserId == appUserId).ExecuteDeleteAsync(ct);
}

/// <summary>EF Core implementation of <see cref="IGmailConnectionRepository"/>.</summary>
public sealed class GmailConnectionRepository(AppDbContext db) : IGmailConnectionRepository
{
    public Task<UserGmailConnection?> FindAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserGmailConnections.AsNoTracking().SingleOrDefaultAsync(r => r.AppUserId == appUserId, ct);

    public Task<UserGmailConnection?> FindForUpdateAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserGmailConnections.SingleOrDefaultAsync(r => r.AppUserId == appUserId, ct);

    public void Add(UserGmailConnection connection) => db.UserGmailConnections.Add(connection);

    public void Remove(UserGmailConnection connection) => db.UserGmailConnections.Remove(connection);

    public Task MarkReconnectAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserGmailConnections.Where(r => r.AppUserId == appUserId)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.NeedsReconnect, true), ct);

    public Task DeleteStatesAsync(Guid appUserId, DateTime now, CancellationToken ct = default) =>
        db.GmailOAuthStates.Where(s => s.ExpiresAt < now || s.AppUserId == appUserId).ExecuteDeleteAsync(ct);

    public Task<GmailOAuthState?> FindStateForUpdateAsync(string state, CancellationToken ct = default) =>
        db.GmailOAuthStates.SingleOrDefaultAsync(s => s.State == state, ct);

    public void AddState(GmailOAuthState state) => db.GmailOAuthStates.Add(state);

    public void RemoveState(GmailOAuthState state) => db.GmailOAuthStates.Remove(state);
}

/// <summary>EF Core implementation of <see cref="IApplicationEmailRepository"/>.</summary>
public sealed class ApplicationEmailRepository(AppDbContext db) : IApplicationEmailRepository
{
    public Task<int> CountSentSinceAsync(Guid appUserId, DateTime since, CancellationToken ct = default) =>
        db.ApplicationEmails.CountAsync(m => m.AppUserId == appUserId && m.Status == ApplicationEmail.Sent &&
            m.CreatedAt >= since, ct);

    public void Add(ApplicationEmail email) => db.ApplicationEmails.Add(email);
}
