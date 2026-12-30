namespace JobAggregator.Application.Abstractions;

public sealed record GoogleTokens(string? RefreshToken, string? AccessToken, string? Email, bool CanSend);

/// <summary>Google refused the refresh token: revoked, password changed or unused for months.</summary>
public sealed class GoogleGrantRevokedException() : Exception("Google no longer accepts this Gmail permission.");

/// <summary>The Google authorization-code flow with PKCE, token refresh and revocation.</summary>
public interface IGoogleOAuthClient
{
    bool IsConfigured { get; }

    /// <summary>The consent page the browser is sent to.</summary>
    string AuthorizeUrl(string state, string codeChallenge);

    Task<GoogleTokens> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct);

    /// <summary>A fresh access token. Throws <see cref="GoogleGrantRevokedException"/> when the permission is gone.</summary>
    Task<string> RefreshAsync(string refreshToken, CancellationToken ct);

    Task RevokeAsync(string token, CancellationToken ct);
}
