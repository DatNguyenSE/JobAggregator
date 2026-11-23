using JobAggregator.BusinessLogic;
using JobAggregator.Presentation.Jobs;
using JobAggregator.DataAccess;
using JobAggregator.DataAccess.Data;
using Microsoft.EntityFrameworkCore;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Swagger;
using JobAggregator.DataAccess.Entities;
using System.Security.Claims;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAWSLambdaHosting(LambdaEventSource.RestApi);
builder.Services.AddBrowserCors(builder.Configuration);
builder.Services.AddDataAccess(builder.Configuration);
builder.Services.AddBusinessLogic();
builder.Services.AddCognitoAuthentication(builder.Configuration);
builder.Services.AddSingleton<IdentityProofValidator>();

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
        Description = "Nhập token theo định dạng: Bearer {token}\n(Mẹo: Khi chạy ở Local Dev, bạn có thể để trống hoặc nhập 'Bearer dev-token' là có full quyền Admin + Pro)",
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
if (app.Environment.IsDevelopment())
{
    app.Use(async (context, next) =>
    {
        // Nếu không có token Cognito hợp lệ, tự động gán tài khoản Dev theo token/header
        if (!context.Request.Headers.ContainsKey("Authorization") || 
            context.Request.Headers.Authorization.ToString().StartsWith("Bearer dev-", StringComparison.OrdinalIgnoreCase))
        {
            var authHeader = context.Request.Headers.Authorization.ToString();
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
        if (app.Environment.IsDevelopment() && sub == "00000000-0000-0000-0000-000000000001")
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

// 2. Nghiệp vụ Người dùng cá nhân & Hồ sơ
app.MapCurrentUser();

// 3. Nghiệp vụ Bảo mật & Liên kết tài khoản
app.MapAccountSecurity();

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
