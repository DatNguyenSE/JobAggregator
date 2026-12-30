using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using JobAggregator.Infrastructure.Networking;
using JobAggregator.Application.Accounts;

namespace JobAggregator.Presentation.Auth;

// Access JWT authorizes the API. This separately validated ID JWT proves provider and recent login.
public sealed class IdentityProofValidator : ILoginProofValidator
{
    private readonly string issuer;
    private readonly string clientId;
    private readonly ConfigurationManager<OpenIdConnectConfiguration> metadata;

    public IdentityProofValidator(IConfiguration config)
    {
        issuer = config["Cognito:Issuer"] ?? throw new InvalidOperationException("Missing Cognito issuer.");
        clientId = config["Cognito:ClientId"] ?? throw new InvalidOperationException("Missing Cognito client.");
        // In the VPC the Cognito metadata and signing keys are fetched over IPv6 (Ipv6Egress); elsewhere as before.
        var documents = Ipv6Egress.Enabled
            ? new HttpDocumentRetriever(new HttpClient(Ipv6Egress.CreateHandler(allowAutoRedirect: false)))
            : new HttpDocumentRetriever();
        metadata = new ConfigurationManager<OpenIdConnectConfiguration>(
            issuer.TrimEnd('/') + "/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(), documents);
    }

    /// <summary>
    /// False for a token that is not a valid proof. A failure to fetch Cognito's signing keys is not an invalid
    /// proof and is thrown.
    /// </summary>
    public async Task<bool> IsValidAsync(string idToken, string subject, bool google, DateTime since, CancellationToken ct)
    {
        try
        {
            await ValidateAsync(idToken, subject, google, since, ct);
            return true;
        }
        catch (Exception ex) when (ex is SecurityTokenException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    private async Task<ClaimsPrincipal> ValidateAsync(string token, string subject, bool google, DateTime since, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 20000) throw new SecurityTokenException();
        var config = await metadata.GetConfigurationAsync(ct);
        ClaimsPrincipal proof;
        try { proof = Validate(token, config); }
        catch (SecurityTokenSignatureKeyNotFoundException) { metadata.RequestRefresh(); throw; }
        if (proof.FindFirst("token_use")?.Value != "id" || proof.FindFirst("sub")?.Value != subject ||
            !long.TryParse(proof.FindFirst("auth_time")?.Value, out var authTime) ||
            authTime < new DateTimeOffset(since).ToUnixTimeSeconds() ||
            authTime > DateTimeOffset.UtcNow.AddSeconds(30).ToUnixTimeSeconds()) throw new SecurityTokenException();
        var identityClaim = proof.FindFirst("identities")?.Value;
        var isGoogle = false;
        if (identityClaim != null)
        {
            using var identities = JsonDocument.Parse(identityClaim);
            isGoogle = identities.RootElement.ValueKind == JsonValueKind.Array &&
                identities.RootElement.EnumerateArray().Any(i => i.TryGetProperty("providerName", out var name) && name.GetString() == "Google");
        }
        if (isGoogle != google || (!google && identityClaim != null)) throw new SecurityTokenException();
        return proof;
    }

    private ClaimsPrincipal Validate(string token, OpenIdConnectConfiguration config) =>
        new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = issuer, ValidateAudience = true, ValidAudience = clientId,
            RequireSignedTokens = true, ValidateIssuerSigningKey = true, IssuerSigningKeys = config.SigningKeys,
            ValidateLifetime = true, RequireExpirationTime = true, ClockSkew = TimeSpan.FromSeconds(30),
            ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 }, RoleClaimType = "cognito:groups"
        }, out _);
}
