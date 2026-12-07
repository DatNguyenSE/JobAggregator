namespace JobAggregator.BusinessLogic.Services;

/// <summary>Validation for employer logo URLs received from scrapers and AI output.</summary>
public static class EmployerLogo
{
    public const int MaxLength = 500;

    /// <summary>Returns the URL when it is an absolute HTTPS URL short enough to store, otherwise null.</summary>
    public static string? Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var url = value.Trim();
        if (url.Length > MaxLength) return null;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;
    }
}