namespace JobAggregator.Application.Abstractions;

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
