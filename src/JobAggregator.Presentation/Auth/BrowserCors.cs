namespace JobAggregator.Presentation.Auth;

/// <summary>CORS for the Angular app: exactly one origin, the methods the API uses and the headers the app sends.</summary>
public static class BrowserCors
{
    public const string PolicyName = "Frontend";

    /// <summary>Configuration key of the browser origin, for example https://d111111abcdef8.cloudfront.net.</summary>
    public const string OriginSetting = "Frontend:Origin";

    /// <summary>Where <c>ng serve</c> runs; used when no origin is configured (a developer machine).</summary>
    public const string LocalOrigin = "http://localhost:4200";

    /// <summary>Header a client sends with a scrape request so that sending it twice creates one run.</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>The configured browser origin, or the local Angular dev server when none is set.</summary>
    public static string Origin(IConfiguration configuration) => configuration[OriginSetting] ?? LocalOrigin;

    public static IServiceCollection AddBrowserCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origin = Origin(configuration);
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.Host == "localhost"))
            || uri.GetLeftPart(UriPartial.Authority) != origin)
            throw new InvalidOperationException($"{OriginSetting} must be an exact HTTPS origin (HTTP localhost is allowed).");

        services.AddCors(options => options.AddPolicy(PolicyName, policy => policy
            .WithOrigins(origin)
            .WithMethods("GET", "POST", "PUT")
            .WithHeaders("Content-Type", "Authorization", IdempotencyKeyHeader)));
        return services;
    }
}
