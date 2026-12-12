using System.Net;
using System.Text;
using System.Text.Json;

namespace JobAggregator.BusinessLogic.Services.ApplyByEmail;

/// <summary>Google OAuth client for "Kết nối Gmail". From configuration section Gmail.</summary>
public sealed class GmailOptions
{
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    /// <summary>Exactly as registered on the Google client, e.g. https://api.example.com/api/account/gmail/callback.</summary>
    public string? RedirectUri { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret)
        && Uri.TryCreate(RedirectUri, UriKind.Absolute, out _);
}

public sealed record GoogleTokens(string? RefreshToken, string? AccessToken, string? Email, bool CanSend);

/// <summary>Google refused the refresh token: revoked, password changed or unused for months.</summary>
public sealed class GoogleGrantRevokedException() : Exception("Google no longer accepts this Gmail permission.");

/// <summary>The authorization-code flow with PKCE, token refresh and revocation, over plain HTTPS calls.</summary>
public sealed class GoogleOAuthClient(HttpClient http, GmailOptions options)
{
    public const string SendScope = "https://www.googleapis.com/auth/gmail.send";
    // openid + email only tell which Gmail address is connected; gmail.send can send but not read mail.
    public const string Scopes = "openid email " + SendScope;
    private const string AuthorizeEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";

    public bool IsConfigured => options.IsConfigured;

    public string AuthorizeUrl(string state, string codeChallenge)
    {
        var query = new Dictionary<string, string>
        {
            ["client_id"] = options.ClientId!, ["redirect_uri"] = options.RedirectUri!, ["response_type"] = "code",
            ["scope"] = Scopes, ["state"] = state, ["code_challenge"] = codeChallenge, ["code_challenge_method"] = "S256",
            // offline + consent so Google returns a refresh token: the user grants once and keeps using it.
            ["access_type"] = "offline", ["prompt"] = "consent", ["include_granted_scopes"] = "false"
        };
        return AuthorizeEndpoint + "?" + string.Join("&", query.Select(pair =>
            Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value)));
    }

    public async Task<GoogleTokens> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct)
    {
        using var json = await PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["code_verifier"] = codeVerifier,
            ["redirect_uri"] = options.RedirectUri!, ["client_id"] = options.ClientId!, ["client_secret"] = options.ClientSecret!
        }, ct);
        var root = json.RootElement;
        var scope = Text(root, "scope") ?? "";
        return new GoogleTokens(Text(root, "refresh_token"), Text(root, "access_token"), EmailFromIdToken(Text(root, "id_token")),
            scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(SendScope));
    }

    /// <summary>A fresh access token. Throws <see cref="GoogleGrantRevokedException"/> when the permission is gone.</summary>
    public async Task<string> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        using var json = await PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken,
            ["client_id"] = options.ClientId!, ["client_secret"] = options.ClientSecret!
        }, ct);
        return Text(json.RootElement, "access_token") ?? throw new HttpRequestException("Google returned no access token.");
    }

    /// <summary>Best effort: a token Google already dropped is fine.</summary>
    public async Task RevokeAsync(string token, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsync(RevokeEndpoint,
                new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }), ct);
        }
        catch (HttpRequestException) { }
    }

    private async Task<JsonDocument> PostTokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        using var response = await http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode) return JsonDocument.Parse(body);
        // Only Google's error code is looked at; the body may echo request details, so it is never logged.
        string? error = null;
        try { using var doc = JsonDocument.Parse(body); error = Text(doc.RootElement, "error"); } catch (JsonException) { }
        if (error == "invalid_grant") throw new GoogleGrantRevokedException();
        throw new HttpRequestException($"Google token endpoint returned {(int)response.StatusCode} {error}".Trim(),
            null, response.StatusCode);
    }

    /// <summary>
    /// The verified email in the ID token. The token comes straight from Google's token endpoint over TLS, so its
    /// claims are read without checking the signature (OpenID Connect Core 3.1.3.7).
    /// </summary>
    public static string? EmailFromIdToken(string? idToken)
    {
        var parts = idToken?.Split('.');
        if (parts is not { Length: 3 }) return null;
        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            var verified = doc.RootElement.TryGetProperty("email_verified", out var flag) &&
                (flag.ValueKind == JsonValueKind.True || (flag.ValueKind == JsonValueKind.String && flag.GetString() == "true"));
            return verified ? ApplyContact.NormalizeEmail(Text(doc.RootElement, "email")) : null;
        }
        catch (Exception error) when (error is FormatException or JsonException) { return null; }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>Sends one message through the connected Gmail. A separate seam so an MCP tool can reuse it later.</summary>
public interface IApplyMailSender
{
    /// <summary>Returns Gmail's message id. Throws <see cref="GoogleGrantRevokedException"/> when the permission is gone.</summary>
    Task<string> SendAsync(string accessToken, ApplyMail mail, CancellationToken ct);
}

public sealed class GmailApplySender(HttpClient http) : IApplyMailSender
{
    private const string SendEndpoint = "https://gmail.googleapis.com/gmail/v1/users/me/messages/send";

    public async Task<string> SendAsync(string accessToken, ApplyMail mail, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, SendEndpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { raw = ApplyMime.ToGmailRaw(ApplyMime.Build(mail)) }),
                Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new GoogleGrantRevokedException();
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            // 403 is also used for quota limits; only a missing permission means the user must reconnect.
            var body = await response.Content.ReadAsStringAsync(ct);
            if (body.Contains("insufficient", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("SCOPE", StringComparison.Ordinal))
                throw new GoogleGrantRevokedException();
        }
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gmail send returned {(int)response.StatusCode}.", null, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return json.RootElement.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "";
    }
}
