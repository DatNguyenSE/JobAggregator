using System.Security.Cryptography;
using System.Text;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.BusinessLogic.Services.ApplyByEmail;

public sealed record GmailStatus(bool Configured, bool Connected, string? Email, bool NeedsReconnect);

public enum GmailConnectResult { Connected, Denied, InvalidState, ScopeMissing, NoRefreshToken, Failed }

/// <summary>The account's Gmail permission: connect once, refresh per send, disconnect at any time.</summary>
public sealed class GmailConnectionService(AppDbContext db, GoogleOAuthClient google, ITokenProtector protector)
{
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    public bool IsConfigured => google.IsConfigured && protector.IsConfigured;

    public async Task<GmailStatus> StatusAsync(Guid accountId, CancellationToken ct = default)
    {
        var row = await db.UserGmailConnections.AsNoTracking().SingleOrDefaultAsync(r => r.AppUserId == accountId, ct);
        return new GmailStatus(IsConfigured, row != null, row?.GoogleEmail, row?.NeedsReconnect ?? false);
    }

    /// <summary>The Google consent URL. The state is single-use, bound to this account and short-lived.</summary>
    public async Task<string?> StartAsync(Guid accountId, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        var now = DateTime.UtcNow;
        await db.GmailOAuthStates.Where(s => s.ExpiresAt < now || s.AppUserId == accountId).ExecuteDeleteAsync(ct);
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(64));
        db.GmailOAuthStates.Add(new GmailOAuthState
        {
            State = state, AppUserId = accountId, CodeVerifier = verifier, ExpiresAt = now.Add(StateLifetime)
        });
        await db.SaveChangesAsync(ct);
        return google.AuthorizeUrl(state, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    /// <summary>Google's redirect back. Anonymous: the state alone identifies the account.</summary>
    public async Task<GmailConnectResult> CompleteAsync(string? state, string? code, string? error, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(state) || state.Length > 64) return GmailConnectResult.InvalidState;
        var now = DateTime.UtcNow;
        var pending = await db.GmailOAuthStates.SingleOrDefaultAsync(s => s.State == state, ct);
        if (pending is null) return GmailConnectResult.InvalidState;
        db.GmailOAuthStates.Remove(pending);
        await db.SaveChangesAsync(ct);
        if (pending.ExpiresAt < now) return GmailConnectResult.InvalidState;
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code)) return GmailConnectResult.Denied;
        if (!await db.AppUsers.AnyAsync(u => u.Id == pending.AppUserId && u.Status == AppUserStatus.Active, ct))
            return GmailConnectResult.InvalidState;

        GoogleTokens tokens;
        try { tokens = await google.ExchangeCodeAsync(code, pending.CodeVerifier, ct); }
        catch (Exception failure) when (failure is HttpRequestException or GoogleGrantRevokedException or System.Text.Json.JsonException)
        { return GmailConnectResult.Failed; }
        if (!tokens.CanSend)
        {
            if (tokens.RefreshToken is not null) await google.RevokeAsync(tokens.RefreshToken, ct);
            return GmailConnectResult.ScopeMissing;
        }
        if (tokens.RefreshToken is null || tokens.Email is null) return GmailConnectResult.NoRefreshToken;

        var encrypted = await protector.ProtectAsync(tokens.RefreshToken, pending.AppUserId, ct);
        var old = await db.UserGmailConnections.SingleOrDefaultAsync(r => r.AppUserId == pending.AppUserId, ct);
        var oldToken = old?.EncryptedRefreshToken;
        if (old is null)
            db.UserGmailConnections.Add(new UserGmailConnection
            {
                AppUserId = pending.AppUserId, GoogleEmail = tokens.Email, EncryptedRefreshToken = encrypted,
                ConnectedAt = now
            });
        else
        {
            old.GoogleEmail = tokens.Email; old.EncryptedRefreshToken = encrypted; old.ConnectedAt = now; old.NeedsReconnect = false;
        }
        await db.SaveChangesAsync(ct);
        // A replaced permission (reconnecting, or another Gmail) is handed back to Google.
        if (oldToken is not null) await RevokeStoredAsync(oldToken, pending.AppUserId, ct);
        return GmailConnectResult.Connected;
    }

    public async Task DisconnectAsync(Guid accountId, CancellationToken ct = default)
    {
        var row = await db.UserGmailConnections.SingleOrDefaultAsync(r => r.AppUserId == accountId, ct);
        if (row is null) return;
        db.UserGmailConnections.Remove(row);
        await db.SaveChangesAsync(ct);
        await RevokeStoredAsync(row.EncryptedRefreshToken, accountId, ct);
    }

    /// <summary>
    /// An access token and the Gmail address, or null when the account has no usable connection. Google refusing
    /// the token marks the connection as needing a reconnect.
    /// </summary>
    public async Task<(string AccessToken, string Email)?> AccessAsync(Guid accountId, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        var row = await db.UserGmailConnections.AsNoTracking().SingleOrDefaultAsync(r => r.AppUserId == accountId, ct);
        if (row is null || row.NeedsReconnect) return null;
        try
        {
            var refresh = await protector.UnprotectAsync(row.EncryptedRefreshToken, accountId, ct);
            return (await google.RefreshAsync(refresh, ct), row.GoogleEmail);
        }
        catch (GoogleGrantRevokedException)
        {
            await MarkReconnectAsync(accountId, ct);
            return null;
        }
    }

    public Task MarkReconnectAsync(Guid accountId, CancellationToken ct = default) =>
        db.UserGmailConnections.Where(r => r.AppUserId == accountId)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.NeedsReconnect, true), ct);

    private async Task RevokeStoredAsync(string encrypted, Guid accountId, CancellationToken ct)
    {
        try { await google.RevokeAsync(await protector.UnprotectAsync(encrypted, accountId, ct), ct); }
        catch (Exception) { /* The row is gone either way; revoking is best effort. */ }
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
