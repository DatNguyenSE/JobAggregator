namespace JobAggregator.Presentation.Auth;

public static class BrowserCors
{
    public const string PolicyName = "Frontend";

    public static IServiceCollection AddBrowserCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origin = configuration["Frontend:Origin"] ?? "http://localhost:4200";
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.Host == "localhost"))
            || uri.GetLeftPart(UriPartial.Authority) != origin)
            throw new InvalidOperationException("Frontend:Origin must be an exact HTTPS origin (HTTP localhost is allowed).");

        services.AddCors(options => options.AddPolicy(PolicyName, policy => policy
            .WithOrigins(origin)
            .WithMethods("GET", "POST", "PUT")
            .WithHeaders("Content-Type", "Authorization", "Idempotency-Key")));
        return services;
    }
}
