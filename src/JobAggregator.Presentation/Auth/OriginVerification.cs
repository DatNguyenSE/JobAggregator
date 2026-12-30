using System.Security.Cryptography;
using System.Text;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// The API Gateway URL is public. CloudFront adds a secret header to every /api/* request it forwards, and the API
/// refuses requests without it, so callers cannot skip CloudFront (its caching rules and security headers).
/// Off when no value is configured: on a developer machine and on stacks without CloudFront hosting.
/// </summary>
public static class OriginVerification
{
    public const string HeaderName = "X-Origin-Verify";
    public const string ConfigurationKey = "OriginVerify:Value";

    public static IApplicationBuilder UseOriginVerification(this IApplicationBuilder app, IConfiguration configuration)
    {
        var expected = configuration[ConfigurationKey];
        if (string.IsNullOrEmpty(expected)) return app;
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return app.Use(async (context, next) =>
        {
            var given = Encoding.UTF8.GetBytes(context.Request.Headers[HeaderName].ToString());
            if (!CryptographicOperations.FixedTimeEquals(given, expectedBytes))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });
    }
}
