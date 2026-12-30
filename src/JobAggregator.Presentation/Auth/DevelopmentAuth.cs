using System.Security.Claims;
using JobAggregator.Application.Accounts;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// Development only, and only with <c>Auth:EnableLocalDevTokens=true</c>: four fixed bearer tokens stand in for
/// Cognito sessions, so the API can be called from Swagger or curl without signing in
/// (docs/operations/local-development.md, section 6). <see cref="UseDevelopmentAuth"/> does nothing in any other
/// environment, and the Angular app always signs in through Cognito.
/// </summary>
internal static class DevelopmentAuth
{
    public const string ConfigurationKey = "Auth:EnableLocalDevTokens";
    public const string AuthenticationType = "DevMockAuth";

    /// <summary>A stand-in account: the token that selects it and the identity it signs in as.</summary>
    /// <param name="StartsWithPro">The account gets a one-year Pro plan the first time it is used.</param>
    private sealed record Account(string Token, string Sub, string Email, bool IsAdmin, ProfileExample? Profile = null,
        string? DisplayName = null, bool StartsWithPro = false);

    private static readonly Account[] Accounts =
    [
        new("dev-admin", "00000000-0000-0000-0000-000000000001", "dev.admin@jobaggregator.local", IsAdmin: true,
            new("Lập trình viên .NET", "C#, ASP.NET Core, PostgreSQL", 24, "TP. Hồ Chí Minh", "Giờ hành chính"),
            DisplayName: "Dev Admin (Local)", StartsWithPro: true),
        new("dev-user-pro", "00000000-0000-0000-0000-000000000002", "user.pro@jobaggregator.local", IsAdmin: false,
            new("Nhân viên văn phòng", "Excel, soạn thảo văn bản", 12, "TP. Hồ Chí Minh", "Giờ hành chính"), StartsWithPro: true),
        new("dev-user-free", "00000000-0000-0000-0000-000000000003", "user.free@jobaggregator.local", IsAdmin: false),
        new("dev-user-limited", "00000000-0000-0000-0000-000000000004", "user.limited@jobaggregator.local", IsAdmin: false,
            new("Nhân viên pha chế", "Pha chế cà phê, phục vụ khách", 6, "TP. Hồ Chí Minh", "Ca sáng")),
    ];

    /// <summary>True for a caller signed in with one of the stand-in tokens.</summary>
    public static bool IsDevelopmentUser(ClaimsPrincipal user) => user.Identity?.AuthenticationType == AuthenticationType;

    /// <summary>
    /// What sign-in needs to know about a stand-in caller (its email and the profile it starts with), or null for
    /// a caller who signed in through Cognito.
    /// </summary>
    public static StandInAccount? StandInFor(ClaimsPrincipal user) =>
        IsDevelopmentUser(user) ? new StandInAccount(user.FindFirst("email")?.Value, AccountOf(user)?.Profile) : null;

    /// <summary>Signs a request in as a stand-in account when its Authorization header is "Bearer &lt;token&gt;".</summary>
    public static void UseDevelopmentAuth(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment() || !app.Configuration.GetValue<bool>(ConfigurationKey)) return;
        var clientId = app.Configuration["Cognito:ClientId"] ?? "local-development";
        app.Use(async (context, next) =>
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            var account = Accounts.FirstOrDefault(candidate => authorization == "Bearer " + candidate.Token);
            if (account is not null) context.User = new ClaimsPrincipal(Identity(account, clientId));
            await next(context);
        });
    }

    /// <summary>
    /// A stand-in account that starts with Pro gets its account row and a one-year Pro plan the first time it is
    /// used, so every feature can be tried on an empty database. A plan that was changed afterwards is left alone.
    /// Returns true for the stand-in administrator, whose account is created here instead of being checked.
    /// </summary>
    public static async Task<bool> EnsureSeededAsync(HttpContext context)
    {
        if (!IsDevelopmentUser(context.User) || AccountOf(context.User) is not { StartsWithPro: true } account) return false;
        var accounts = context.RequestServices.GetRequiredService<IAccountRepository>();
        var unitOfWork = context.RequestServices.GetRequiredService<IUnitOfWork>();
        var ct = context.RequestAborted;
        var row = await accounts.FindBySubAsync(account.Sub, ct);
        if (row == null)
        {
            row = new AppUser
            {
                Id = Guid.Parse(account.Sub),
                CognitoSub = account.Sub,
                DisplayName = account.DisplayName,
                Status = AppUserStatus.Active,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            accounts.Add(row);
            await unitOfWork.SaveChangesAsync(ct);
        }
        if (await accounts.FindSubscriptionAsync(row.Id, ct) is null)
        {
            accounts.AddSubscription(new UserSubscription
            {
                AppUserId = row.Id,
                PlanCode = PlanCodes.Pro,
                ExpiresAt = DateTime.UtcNow.AddYears(1),
                Version = 1,
                UpdatedAt = DateTime.UtcNow
            });
            await unitOfWork.SaveChangesAsync(ct);
        }
        return account.IsAdmin;
    }

    private static Account? AccountOf(ClaimsPrincipal user)
    {
        var sub = user.Sub();
        return Accounts.FirstOrDefault(account => account.Sub == sub);
    }

    private static ClaimsIdentity Identity(Account account, string clientId)
    {
        var claims = new List<Claim>
        {
            new(ClaimsPrincipalExtensions.SubjectClaim, account.Sub),
            new("email", account.Email),
            new(ClaimTypes.Role, account.IsAdmin ? CognitoAuthentication.AdminRole : "User"),
            new("token_use", "access"),
            new("client_id", clientId)
        };
        if (account.IsAdmin) claims.Add(new(CognitoAuthentication.GroupsClaim, CognitoAuthentication.AdminRole));
        return new ClaimsIdentity(claims, AuthenticationType);
    }
}
