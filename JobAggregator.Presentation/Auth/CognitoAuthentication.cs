using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace JobAggregator.Presentation.Auth;

public static class CognitoAuthentication
{
    public static IServiceCollection AddCognitoAuthentication(this IServiceCollection services, IConfiguration config)
    {
        var issuer = config["Cognito:Issuer"];
        var clientId = config["Cognito:ClientId"];
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.Authority = issuer;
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
                NameClaimType = "sub", RoleClaimType = "cognito:groups"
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
            options.AddPolicy("Admin", policy => policy.RequireAuthenticatedUser().RequireRole("Admin"));
        });
        return services;
    }
}
