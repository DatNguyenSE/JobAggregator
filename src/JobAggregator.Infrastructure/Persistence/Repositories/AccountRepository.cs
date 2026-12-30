using JobAggregator.Application.Abstractions;
using JobAggregator.Application.Accounts;
using JobAggregator.Application.Admin;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IAccountRepository"/>. The writes marked "at once" are PostgreSQL upserts
/// (<c>INSERT ... ON CONFLICT</c>): one statement each, so two requests of the same person at once cannot both
/// insert. EF Core has no upsert of its own.
/// </summary>
public sealed class AccountRepository(AppDbContext db) : IAccountRepository
{
    public Task<AppUser?> FindBySubAsync(string cognitoSub, CancellationToken ct = default) =>
        db.AppUsers.AsNoTracking().SingleOrDefaultAsync(u => u.CognitoSub == cognitoSub, ct);

    public Task<AppUser?> FindBySubForUpdateAsync(string cognitoSub, CancellationToken ct = default) =>
        db.AppUsers.SingleOrDefaultAsync(u => u.CognitoSub == cognitoSub, ct);

    public Task<AppUser?> FindActiveBySubForUpdateAsync(string cognitoSub, CancellationToken ct = default) =>
        db.AppUsers.SingleOrDefaultAsync(u => u.CognitoSub == cognitoSub && u.Status == AppUserStatus.Active, ct);

    public Task<AppUser?> FindByIdAsync(Guid appUserId, CancellationToken ct = default) =>
        db.AppUsers.AsNoTracking().SingleOrDefaultAsync(u => u.Id == appUserId, ct);

    public Task<AppUser?> FindByIdForUpdateAsync(Guid appUserId, CancellationToken ct = default) =>
        db.AppUsers.SingleOrDefaultAsync(u => u.Id == appUserId, ct);

    public Task<bool> ExistsAsync(Guid appUserId, CancellationToken ct = default) =>
        db.AppUsers.AnyAsync(u => u.Id == appUserId, ct);

    public void Add(AppUser user) => db.AppUsers.Add(user);

    public Task<Guid?> FindActiveIdAsync(string cognitoSub, CancellationToken ct = default) =>
        db.AppUsers.AsNoTracking()
            .Where(user => user.CognitoSub == cognitoSub && user.Status == AppUserStatus.Active)
            .Select(user => (Guid?)user.Id)
            .SingleOrDefaultAsync(ct);

    public Task<bool> IsInactiveAsync(string cognitoSub, CancellationToken ct = default) =>
        db.AppUsers.AnyAsync(u => u.CognitoSub == cognitoSub && u.Status != AppUserStatus.Active, ct);

    public Task<AppUserStatus?> StatusOfAsync(Guid appUserId, CancellationToken ct = default) =>
        db.AppUsers.AsNoTracking().Where(u => u.Id == appUserId).Select(u => (AppUserStatus?)u.Status).SingleOrDefaultAsync(ct);

    public Task CreateOrCompleteAsync(string cognitoSub, string? email, DateTime now, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "AppUsers" ("Id", "CognitoSub", "Email", "Status", "CreatedAt", "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {cognitoSub}, {email}, 'Active', {now}, {now})
            ON CONFLICT ("CognitoSub") DO UPDATE
            SET "Email" = EXCLUDED."Email", "UpdatedAt" = EXCLUDED."UpdatedAt"
            WHERE "AppUsers"."Email" IS NULL AND EXCLUDED."Email" IS NOT NULL
                AND "AppUsers"."Status" = 'Active'
            """, ct);

    public Task RecordSignInAsync(Guid appUserId, DateTime now, CancellationToken ct = default) =>
        db.AppUsers.Where(u => u.Id == appUserId)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.LastLoginAt, now), ct);

    public Task FillNameAndAvatarAsync(Guid appUserId, string? displayName, string? avatarUrl, CancellationToken ct = default) =>
        db.AppUsers.Where(u => u.Id == appUserId).ExecuteUpdateAsync(update => update
            .SetProperty(u => u.DisplayName, u => u.DisplayName == null || u.DisplayName == "" ? displayName : u.DisplayName)
            .SetProperty(u => u.AvatarUrl, u => u.AvatarUrl ?? avatarUrl), ct);

    public async Task<bool> HasOwnDataAsync(string cognitoSub, Guid? appUserId, CancellationToken ct = default) =>
        await db.ScrapeRuns.AnyAsync(x => x.OwnerId == cognitoSub, ct) ||
        (appUserId is { } id && (await db.UserSubscriptions.AnyAsync(x => x.AppUserId == id, ct) ||
            await db.FacebookGroupDailyUsages.AnyAsync(x => x.AppUserId == id, ct) ||
            await db.UserProfiles.AnyAsync(x => x.AppUserId == id && x.DesiredJobTitle != "", ct) ||
            await db.AccountIdentities.AnyAsync(x => x.AppUserId == id, ct))) ||
        await db.AdminAudits.AnyAsync(x => x.ActorSub == cognitoSub, ct);

    public async Task<IReadOnlyList<AccountListRow>> ListPrimaryAccountsAsync(int skip, int take, CancellationToken ct = default) =>
        await db.AppUsers.AsNoTracking()
            .Where(u => !db.AccountIdentities.Any(i => i.CognitoSub == u.CognitoSub))
            .OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id)
            .Skip(skip).Take(take)
            .Select(u => new AccountListRow(u.Id, u.DisplayName, u.CognitoSub, u.Status,
                db.UserSubscriptions.Where(s => s.AppUserId == u.Id)
                    .Select(s => new SubscriptionSummary(s.PlanCode, s.ExpiresAt, s.Version)).FirstOrDefault()))
            .ToListAsync(ct);

    public async Task<(int Accounts, int ActivePro, int Suspended)> CountPrimaryAccountsAsync(DateTime now, CancellationToken ct = default)
    {
        var accounts = db.AppUsers.AsNoTracking().Where(u => !db.AccountIdentities.Any(i => i.CognitoSub == u.CognitoSub));
        return (await accounts.CountAsync(ct),
            await db.UserSubscriptions.AsNoTracking().CountAsync(s =>
                s.PlanCode == PlanCodes.Pro && s.ExpiresAt > now && accounts.Any(u => u.Id == s.AppUserId), ct),
            await accounts.CountAsync(u => u.Status == AppUserStatus.Suspended, ct));
    }

    public Task<AccountIdentity?> FindIdentityAsync(string cognitoSub, CancellationToken ct = default) =>
        db.AccountIdentities.AsNoTracking().SingleOrDefaultAsync(x => x.CognitoSub == cognitoSub, ct);

    public Task<bool> IsLinkedSignInAsync(string cognitoSub, CancellationToken ct = default) =>
        db.AccountIdentities.AnyAsync(i => i.CognitoSub == cognitoSub, ct);

    public Task<bool> IsLinkedAccountAsync(Guid appUserId, CancellationToken ct = default) =>
        db.AccountIdentities.AnyAsync(i => db.AppUsers.Any(u => u.Id == appUserId && u.CognitoSub == i.CognitoSub), ct);

    public Task<bool> HasLinkedSignInsAsync(Guid appUserId, CancellationToken ct = default) =>
        db.AccountIdentities.AnyAsync(x => x.AppUserId == appUserId, ct);

    public Task<bool> LinkExistsAsync(string cognitoSub, Guid appUserId, CancellationToken ct = default) =>
        db.AccountIdentities.AnyAsync(x => x.CognitoSub == cognitoSub || x.AppUserId == appUserId, ct);

    public Task<List<string>> LinkedSignInsAsync(Guid appUserId, CancellationToken ct = default) =>
        db.AccountIdentities.Where(i => i.AppUserId == appUserId).Select(i => i.CognitoSub).ToListAsync(ct);

    public void AddIdentity(AccountIdentity identity) => db.AccountIdentities.Add(identity);

    public Task<UserSubscription?> FindSubscriptionAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserSubscriptions.AsNoTracking().SingleOrDefaultAsync(s => s.AppUserId == appUserId, ct);

    public Task<UserSubscription?> FindSubscriptionForUpdateAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserSubscriptions.SingleOrDefaultAsync(s => s.AppUserId == appUserId, ct);

    public void AddSubscription(UserSubscription subscription) => db.UserSubscriptions.Add(subscription);

    public Task<UserProfile?> FindProfileAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(r => r.AppUserId == appUserId, ct);

    public Task<bool> HasProfileAsync(Guid appUserId, CancellationToken ct = default) =>
        db.UserProfiles.AnyAsync(row => row.AppUserId == appUserId, ct);

    public Task EnsureProfileAsync(Guid appUserId, ProfileExample? example, DateTime now, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserProfiles"
                ("AppUserId", "DesiredJobTitle", "Skills", "ExperienceMonths", "Province",
                 "PreferredShifts", "CreatedAt", "UpdatedAt")
            VALUES ({appUserId}, {example?.Title ?? ""}, {example?.Skills}, {example?.Months},
                {example?.Province}, {example?.Shifts}, {now}, {now})
            ON CONFLICT ("AppUserId") DO NOTHING
            """, ct);

    public Task SaveProfileAsync(UserProfile profile, bool keepFullName, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserProfiles"
                ("AppUserId", "DesiredJobTitle", "Skills", "ExperienceMonths", "Province", "District",
                 "PreferredShifts", "SalaryMinVnd", "SalaryMaxVnd", "SalaryPeriod", "FullName", "CreatedAt", "UpdatedAt")
            VALUES ({profile.AppUserId}, {profile.DesiredJobTitle}, {profile.Skills}, {profile.ExperienceMonths},
                {profile.Province}, {profile.District}, {profile.PreferredShifts}, {profile.SalaryMinVnd},
                {profile.SalaryMaxVnd}, {profile.SalaryPeriod}, {profile.FullName}, {profile.CreatedAt}, {profile.UpdatedAt})
            ON CONFLICT ("AppUserId") DO UPDATE SET
                "DesiredJobTitle" = EXCLUDED."DesiredJobTitle", "Skills" = EXCLUDED."Skills",
                "ExperienceMonths" = EXCLUDED."ExperienceMonths", "Province" = EXCLUDED."Province",
                "District" = EXCLUDED."District", "PreferredShifts" = EXCLUDED."PreferredShifts",
                "SalaryMinVnd" = EXCLUDED."SalaryMinVnd", "SalaryMaxVnd" = EXCLUDED."SalaryMaxVnd",
                "SalaryPeriod" = EXCLUDED."SalaryPeriod",
                "FullName" = CASE WHEN {keepFullName} THEN "UserProfiles"."FullName" ELSE EXCLUDED."FullName" END,
                "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);

    public Task SaveFullNameAsync(Guid appUserId, string? fullName, DateTime now, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserProfiles" ("AppUserId", "DesiredJobTitle", "FullName", "CreatedAt", "UpdatedAt")
            VALUES ({appUserId}, {""}, {fullName}, {now}, {now})
            ON CONFLICT ("AppUserId") DO UPDATE SET "FullName" = EXCLUDED."FullName", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);

    public Task<List<IdentitySyncState>> SyncStatesAsync(IReadOnlyCollection<Guid> appUserIds, CancellationToken ct = default)
    {
        var ids = appUserIds.ToList();
        return db.IdentitySyncStates.AsNoTracking().Where(s => ids.Contains(s.AppUserId)).ToListAsync(ct);
    }

    public Task RecordIdentitySyncAsync(IdentitySyncState state, CancellationToken ct = default)
    {
        var status = state.Status.ToString();
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "IdentitySyncStates"
                ("CognitoSub", "AppUserId", "Status", "DesiredStatus", "ErrorCode", "Message", "UpdatedAt")
            VALUES ({state.CognitoSub}, {state.AppUserId}, {status}, {state.DesiredStatus}, {state.ErrorCode},
                {state.Message}, {state.UpdatedAt})
            ON CONFLICT ("CognitoSub") DO UPDATE SET
                "AppUserId" = EXCLUDED."AppUserId", "Status" = EXCLUDED."Status",
                "DesiredStatus" = EXCLUDED."DesiredStatus", "ErrorCode" = EXCLUDED."ErrorCode",
                "Message" = EXCLUDED."Message", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);
    }

    public Task DeleteStaleLinkRequestsAsync(Guid appUserId, DateTime now, CancellationToken ct = default) =>
        db.AccountLinkRequests
            .Where(x => x.ExpiresAt < now || (x.AppUserId == appUserId && x.CompletedBySub == null))
            .ExecuteDeleteAsync(ct);

    public Task<AccountLinkRequest?> FindLinkRequestForUpdateAsync(string ticketHash, CancellationToken ct = default) =>
        db.AccountLinkRequests.SingleOrDefaultAsync(x => x.TicketHash == ticketHash, ct);

    public void AddLinkRequest(AccountLinkRequest request) => db.AccountLinkRequests.Add(request);
}
