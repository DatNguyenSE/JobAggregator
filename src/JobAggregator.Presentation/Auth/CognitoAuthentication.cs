using Microsoft.AspNetCore.Authentication.JwtBearer;
using JobAggregator.Infrastructure.Networking;
using Microsoft.IdentityModel.Tokens;

namespace JobAggregator.Presentation.Auth;

public static class CognitoAuthentication
{
    /// <summary>The Cognito group whose members administer the app; it arrives in the token as a role.</summary>
    public const string AdminRole = "Admin";

    /// <summary>Authorization policy of the /api/admin routes.</summary>
    public const string AdminPolicy = "Admin";

    /// <summary>Claim of a Cognito access token that lists the caller's groups.</summary>
    public const string GroupsClaim = "cognito:groups";

    public static IServiceCollection AddCognitoAuthentication(this IServiceCollection services, IConfiguration config)
    {
        var issuer = config["Cognito:Issuer"];
        var clientId = config["Cognito:ClientId"];
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.Authority = issuer;
            // In the VPC the signing keys are fetched over IPv6 (Ipv6Egress); elsewhere the default handler is kept.
            if (Ipv6Egress.Enabled) options.BackchannelHttpHandler = Ipv6Egress.CreateHandler(allowAutoRedirect: false);
            options.RequireHttpsMetadata = true;
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = issuer,
                // Cognito access tokens identify the app in client_id, not the ID-token aud.
                ValidateAudience = false,
                ValidateLifetime = true, RequireExpirationTime = true,
                RequireSignedTokens = true, ValidateIssuerSigningKey = true,
                ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "sub", RoleClaimType = GroupsClaim
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    var user = context.Principal!;
                    if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(clientId)
                        || user.FindFirst("token_use")?.Value != "access"
                        || user.FindFirst("client_id")?.Value != clientId
                        || !Guid.TryParse(user.FindFirst("sub")?.Value, out _))
                        context.Fail("Invalid Cognito access token.");
                    return Task.CompletedTask;
                }
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(AdminPolicy, policy => policy.RequireAuthenticatedUser().RequireRole(AdminRole));
        });
        return services;
    }
}
