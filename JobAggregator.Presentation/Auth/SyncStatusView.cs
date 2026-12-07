using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Runtime;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// Reads and writes IdentitySyncState so the admin UI shows the real outcome of the last attempt to
/// mirror an AppUser's status onto Cognito, instead of always reporting "Synced".
/// </summary>
internal static class SyncStatusView
{
    public record View(string state, string? desiredStatus, string? updatedAt, string? errorCode, string? message);

    public static readonly View Synced = new("Synced", null, null, null, null);

    /// <summary>
    /// Calls Cognito for each identity and records the per-identity outcome. Never throws: a failed
    /// identity is recorded as Failed and the loop continues, so one bad identity cannot hide the result
    /// of the others or abort an already-committed DB status change.
    /// </summary>
    public static async Task ApplyAndRecordAsync(AppDbContext db, AmazonCognitoIdentityProviderClient cognitoClient,
        string userPoolId, Guid appUserId, IEnumerable<string> identities, string desiredStatus, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        foreach (var identitySub in identities)
        {
            string? errorCode = null, message = null;
            try
            {
                if (desiredStatus == nameof(AppUserStatus.Suspended))
                    await cognitoClient.AdminDisableUserAsync(new AdminDisableUserRequest { UserPoolId = userPoolId, Username = identitySub }, ct);
                else
                    await cognitoClient.AdminEnableUserAsync(new AdminEnableUserRequest { UserPoolId = userPoolId, Username = identitySub }, ct);
            }
            catch (Exception ex) when (ex is AmazonCognitoIdentityProviderException or AmazonServiceException or AmazonClientException)
            {
                errorCode = (ex as AmazonServiceException)?.ErrorCode ?? ex.GetType().Name;
                message = ex.Message;
            }

            var state = await db.IdentitySyncStates.FindAsync([identitySub], ct);
            if (state == null)
            {
                state = new IdentitySyncState { CognitoSub = identitySub, AppUserId = appUserId };
                db.IdentitySyncStates.Add(state);
            }
            state.AppUserId = appUserId;
            state.DesiredStatus = desiredStatus;
            state.Status = errorCode is null ? IdentitySyncStatus.Synced : IdentitySyncStatus.Failed;
            state.ErrorCode = errorCode;
            state.Message = message;
            state.UpdatedAt = now;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Worst-case view across one user's identities: any Failed makes the whole user Failed.</summary>
    public static async Task<View> LoadOneAsync(AppDbContext db, Guid appUserId, CancellationToken ct)
    {
        var rows = await db.IdentitySyncStates.AsNoTracking().Where(s => s.AppUserId == appUserId).ToListAsync(ct);
        return Summarize(rows);
    }

    public static async Task<Dictionary<Guid, View>> LoadAsync(AppDbContext db, IEnumerable<Guid> appUserIds, CancellationToken ct)
    {
        var ids = appUserIds.ToList();
        var rows = await db.IdentitySyncStates.AsNoTracking().Where(s => ids.Contains(s.AppUserId)).ToListAsync(ct);
        return rows.GroupBy(s => s.AppUserId).ToDictionary(g => g.Key, g => Summarize(g.ToList()));
    }

    private static View Summarize(List<IdentitySyncState> rows)
    {
        if (rows.Count == 0) return Synced;
        var failed = rows.Where(r => r.Status == IdentitySyncStatus.Failed).ToList();
        if (failed.Count == 0) return Synced;
        var worst = failed.OrderByDescending(r => r.UpdatedAt).First();
        return new View("Failed", worst.DesiredStatus, worst.UpdatedAt.ToString("O"), worst.ErrorCode, worst.Message);
    }
}
