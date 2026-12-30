using System.Security.Cryptography;
using System.Text;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.ApplyByEmail;

public sealed record GmailStatus(bool Configured, bool Connected, string? Email, bool NeedsReconnect);

public enum GmailConnectResult { Connected, Denied, InvalidState, ScopeMissing, NoRefreshToken, Failed }

/// <summary>The account's Gmail permission: connect once, refresh per send, disconnect at any time.</summary>
public interface IGmailConnectionService
{
    /// <summary>False when Google sign-in or the token key is not configured.</summary>
    bool IsConfigured { get; }

    Task<GmailStatus> StatusAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>The Google consent URL. The state is single-use, bound to this account and short-lived.</summary>
    Task<string?> StartAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Google's redirect back. Anonymous: the state alone identifies the account.</summary>
    Task<GmailConnectResult> CompleteAsync(string? state, string? code, string? error, CancellationToken ct = default);

    Task DisconnectAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>
    /// An access token and the Gmail address, or null when the account has no usable connection. Google refusing
    /// the token marks the connection as needing a reconnect.
    /// </summary>
    Task<(string AccessToken, string Email)?> AccessAsync(Guid accountId, CancellationToken ct = default);

    Task MarkReconnectAsync(Guid accountId, CancellationToken ct = default);
}

/// <inheritdoc cref="IGmailConnectionService"/>
public sealed class GmailConnectionService(IGmailConnectionRepository connections, IAccountRepository accounts,
    IUnitOfWork unitOfWork, IGoogleOAuthClient google, ITokenProtector protector) : IGmailConnectionService
{
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    public bool IsConfigured => google.IsConfigured && protector.IsConfigured;

    public async Task<GmailStatus> StatusAsync(Guid accountId, CancellationToken ct = default)
    {
        var row = await connections.FindAsync(accountId, ct);
        return new GmailStatus(IsConfigured, row != null, row?.GoogleEmail, row?.NeedsReconnect ?? false);
    }

    public async Task<string?> StartAsync(Guid accountId, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        var now = DateTime.UtcNow;
        await connections.DeleteStatesAsync(accountId, now, ct);
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(64));
        connections.AddState(new GmailOAuthState
        {
            State = state, AppUserId = accountId, CodeVerifier = verifier, ExpiresAt = now.Add(StateLifetime)
        });
        await unitOfWork.SaveChangesAsync(ct);
        return google.AuthorizeUrl(state, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    public async Task<GmailConnectResult> CompleteAsync(string? state, string? code, string? error, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(state) || state.Length > 64) return GmailConnectResult.InvalidState;
        var now = DateTime.UtcNow;
        var pending = await connections.FindStateForUpdateAsync(state, ct);
        if (pending is null) return GmailConnectResult.InvalidState;
        connections.RemoveState(pending);
        await unitOfWork.SaveChangesAsync(ct);
        if (pending.ExpiresAt < now) return GmailConnectResult.InvalidState;
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code)) return GmailConnectResult.Denied;
        if (await accounts.StatusOfAsync(pending.AppUserId, ct) != AppUserStatus.Active)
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
        var old = await connections.FindForUpdateAsync(pending.AppUserId, ct);
        var oldToken = old?.EncryptedRefreshToken;
        if (old is null)
            connections.Add(new UserGmailConnection
            {
                AppUserId = pending.AppUserId, GoogleEmail = tokens.Email, EncryptedRefreshToken = encrypted,
                ConnectedAt = now
            });
        else
        {
            old.GoogleEmail = tokens.Email; old.EncryptedRefreshToken = encrypted; old.ConnectedAt = now; old.NeedsReconnect = false;
        }
        await unitOfWork.SaveChangesAsync(ct);
        // A replaced permission (reconnecting, or another Gmail) is handed back to Google.
        if (oldToken is not null) await RevokeStoredAsync(oldToken, pending.AppUserId, ct);
        return GmailConnectResult.Connected;
    }

    public async Task DisconnectAsync(Guid accountId, CancellationToken ct = default)
    {
        var row = await connections.FindForUpdateAsync(accountId, ct);
        if (row is null) return;
        connections.Remove(row);
        await unitOfWork.SaveChangesAsync(ct);
        await RevokeStoredAsync(row.EncryptedRefreshToken, accountId, ct);
    }

    public async Task<(string AccessToken, string Email)?> AccessAsync(Guid accountId, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        var row = await connections.FindAsync(accountId, ct);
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
        connections.MarkReconnectAsync(accountId, ct);

    private async Task RevokeStoredAsync(string encrypted, Guid accountId, CancellationToken ct)
    {
        try { await google.RevokeAsync(await protector.UnprotectAsync(encrypted, accountId, ct), ct); }
        catch (Exception) { /* The row is gone either way; revoking is best effort. */ }
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
