using JobAggregator.BusinessLogic;
using JobAggregator.BusinessLogic.Services.ApplyByEmail;
using JobAggregator.Presentation.Apply;
using JobAggregator.Presentation.Jobs;
using JobAggregator.DataAccess;
using JobAggregator.DataAccess.Data;
using Microsoft.EntityFrameworkCore;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Configuration;
using JobAggregator.Presentation.Swagger;
using JobAggregator.DataAccess.Entities;
using System.Security.Claims;
using Microsoft.OpenApi.Models;
using JobAggregator.Presentation;

// The AI Processor on Fargate (prod) runs this assembly with one argument; the Lambda functions pass none.
if (args is [ProcessingWorker.Command])
{
    Environment.ExitCode = await ProcessingWorker.RunAsync(Environment.GetEnvironmentVariable, Console.Out);
    return;
}
var builder = WebApplication.CreateBuilder(args);
// On AWS: database, Apify, Gmail and origin secrets read from Secrets Manager at start (ARNs in environment variables).
builder.Configuration.AddRuntimeSecrets();
builder.Services.AddAWSLambdaHosting(LambdaEventSource.RestApi);
builder.Services.AddBrowserCors(builder.Configuration);
builder.Services.AddDataAccess(builder.Configuration);
builder.Services.AddBusinessLogic();
builder.Services.AddCognitoAuthentication(builder.Configuration);
builder.Services.AddSingleton<IdentityProofValidator>();
// Apply by email: Google OAuth client (section Gmail) and, on a developer machine without KMS, a local token key.
builder.Services.AddSingleton(builder.Configuration.GetSection("Gmail").Get<GmailOptions>() ?? new GmailOptions());
if (builder.Environment.IsDevelopment() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GMAIL_TOKEN_KMS_KEY_ID")))
{
    builder.Services.AddDataProtection();
    builder.Services.AddScoped<ITokenProtector, DevelopmentTokenProtector>();
}
// Without CV_BUCKET on a developer machine, CVs go to temp-storage/ on disk (like raw scrape data without S3).
var localCvStorage = builder.Environment.IsDevelopment() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CV_BUCKET"));
if (localCvStorage)
{
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICvStorage, LocalCvStorage>();
}

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Job Aggregator API",
        Version = "v1",
        Description = "Tài liệu và công cụ thử nghiệm API cho Job Aggregator MVP - Phân chia theo nhóm nghiệp vụ"
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Nhập Cognito access token theo định dạng: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });

    // Định nghĩa thứ tự và mô tả chi tiết cho từng nhóm nghiệp vụ trên Swagger UI
    c.DocumentFilter<SwaggerTagDescriptionsFilter>();
});

var app = builder.Build();
// Behind CloudFront: refuse requests that did not come through it (no-op when no origin secret is configured).
app.UseOriginVerification(app.Configuration);
app.UseCors(BrowserCors.PolicyName);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Job Aggregator API v1");
        c.RoutePrefix = "swagger";
        c.DocExpansion(Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.List);
        c.EnableFilter();
        c.DisplayRequestDuration();
    });
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

// ==========================================
// [DEV TOGGLE] Chế độ Bypass Auth khi chạy ở Localhost (Hỗ trợ chuyển đổi User Admin / Pro / Free)
// ==========================================
if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Auth:EnableLocalDevTokens"))
{
    app.Use(async (context, next) =>
    {
        var authHeader = context.Request.Headers.Authorization.ToString();
        if (authHeader is "Bearer dev-admin" or "Bearer dev-user-pro" or "Bearer dev-user-free" or "Bearer dev-user-limited")
        {
            var devUserSub = "00000000-0000-0000-0000-000000000001";
            var devEmail = "dev.admin@jobaggregator.local";
            var devRole = "Admin";

            if (authHeader.Contains("dev-user-pro", StringComparison.OrdinalIgnoreCase))
            {
                devUserSub = "00000000-0000-0000-0000-000000000002";
                devEmail = "user.pro@jobaggregator.local";
                devRole = "User";
            }
            else if (authHeader.Contains("dev-user-free", StringComparison.OrdinalIgnoreCase))
            {
                devUserSub = "00000000-0000-0000-0000-000000000003";
                devEmail = "user.free@jobaggregator.local";
                devRole = "User";
            }
            else if (authHeader.Contains("dev-user-limited", StringComparison.OrdinalIgnoreCase))
            {
                devUserSub = "00000000-0000-0000-0000-000000000004";
                devEmail = "user.limited@jobaggregator.local";
                devRole = "User";
            }

            var claims = new List<Claim>
            {
                new("sub", devUserSub),
                new("email", devEmail),
                new(ClaimTypes.Role, devRole),
                new("token_use", "access"),
                new("client_id", builder.Configuration["Cognito:ClientId"] ?? "3vn2393bbgadsd25bog6ijbuqg")
            };
            if (devRole == "Admin")
            {
                claims.Add(new("cognito:groups", "Admin"));
            }

            var identity = new ClaimsIdentity(claims, "DevMockAuth");
            context.User = new ClaimsPrincipal(identity);
        }
        await next(context);
    });
}

app.UseAuthentication();
app.UseAccountIdentity();
app.UseAuthorization();

// Check current account state independently of possibly still-valid JWTs.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        var sub = context.User.FindFirst("sub")!.Value;
        var db = context.RequestServices.GetRequiredService<AppDbContext>();

        // [DEV SEED] Đảm bảo Dev User luôn tồn tại và có gói Pro trong Database
        if (context.User.Identity.AuthenticationType == "DevMockAuth" && sub == "00000000-0000-0000-0000-000000000001")
        {
            var devUser = await db.AppUsers.FirstOrDefaultAsync(u => u.CognitoSub == sub, context.RequestAborted);
            if (devUser == null)
            {
                devUser = new AppUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                    CognitoSub = sub,
                    DisplayName = "Dev Admin (Local)",
                    Status = AppUserStatus.Active,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                db.AppUsers.Add(devUser);
                await db.SaveChangesAsync(context.RequestAborted);
            }

            var subRow = await db.UserSubscriptions.FirstOrDefaultAsync(s => s.AppUserId == devUser.Id, context.RequestAborted);
            if (subRow == null)
            {
                db.UserSubscriptions.Add(new UserSubscription
                {
                    AppUserId = devUser.Id,
                    PlanCode = "Pro",
                    ExpiresAt = DateTime.UtcNow.AddYears(1),
                    Version = 1,
                    UpdatedAt = DateTime.UtcNow
                });
                await db.SaveChangesAsync(context.RequestAborted);
            }
        }
        else if (await db.AppUsers.AnyAsync(u => u.CognitoSub == sub && u.Status != AppUserStatus.Active, context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            if (context.Request.Headers.TryGetValue("Origin", out var origin))
            {
                context.Response.Headers.AccessControlAllowOrigin = origin;
                context.Response.Headers.AccessControlAllowCredentials = "true";
            }
            await context.Response.WriteAsync("{\"code\":\"account_suspended\",\"message\":\"Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.\"}");
            return;
        }
    }
    await next(context);
});

// ==========================================
// [ROUTING] Đăng ký API theo từng nhóm nghiệp vụ
// ==========================================

// 1. Nghiệp vụ Quản trị Hệ thống (Admin)
app.MapPlanAdmin();
app.MapCatalogSettingsAdmin();

// 2. Nghiệp vụ Người dùng cá nhân & Hồ sơ
app.MapCurrentUser();

// 3. Nghiệp vụ Bảo mật & Liên kết tài khoản
app.MapAccountSecurity();
app.MapUserProfile();
app.MapApplyByEmail();
if (localCvStorage) LocalCvStorage.MapLocalCvUpload(app);

// 4. Nghiệp vụ Bảo trì cơ sở dữ liệu
app.MapPost("/api/jobs/init-db", async (HttpContext context, AppDbContext db) =>
{
    if (!app.Environment.IsDevelopment()) return Results.NotFound();
    await db.Database.MigrateAsync();
    return Results.Ok(new { Message = "Migration complete" });
})
.RequireAuthorization("Admin")
.WithTags("System Maintenance")
.WithSummary("Khởi chạy database migration")
.WithDescription("Tự động áp dụng EF Core Migrations vào database (Chỉ cho phép chạy ở môi trường Development).");

// ==========================================
// 5. Nghiệp vụ Vieclam24h
// ==========================================
app.MapJobEndpoints();

app.Run();
