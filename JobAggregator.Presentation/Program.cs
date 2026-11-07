using JobAggregator.BusinessLogic;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.DataAccess;
using JobAggregator.DataAccess.Data;
using Microsoft.EntityFrameworkCore;
using JobAggregator.Presentation.Auth;
using JobAggregator.DataAccess.Entities;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAWSLambdaHosting(LambdaEventSource.RestApi);
builder.Services.AddBrowserCors(builder.Configuration);
builder.Services.AddDataAccess(builder.Configuration);
builder.Services.AddBusinessLogic();
builder.Services.AddCognitoAuthentication(builder.Configuration);
builder.Services.AddSingleton<IdentityProofValidator>();
var app = builder.Build();
app.UseCors(BrowserCors.PolicyName);

// ==========================================
// [DEV TOGGLE] Chế độ Bypass Auth khi chạy ở Localhost
// ==========================================
if (app.Environment.IsDevelopment())
{
    app.Use(async (context, next) =>
    {
        // Nếu không có token Cognito hợp lệ, tự động gán tài khoản Dev Admin Pro
        if (!context.Request.Headers.ContainsKey("Authorization") || 
            context.Request.Headers.Authorization.ToString().StartsWith("Bearer dev-", StringComparison.OrdinalIgnoreCase))
        {
            var claims = new List<Claim>
            {
                new("sub", "00000000-0000-0000-0000-000000000001"),
                new("email", "dev.admin@jobaggregator.local"),
                new("cognito:groups", "Admin"),
                new(ClaimTypes.Role, "Admin"),
                new("token_use", "access"),
                new("client_id", builder.Configuration["Cognito:ClientId"] ?? "3vn2393bbgadsd25bog6ijbuqg")
            };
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

app.MapCurrentUser();
app.MapAccountSecurity();
app.MapPlanAdmin();
app.MapPost("/api/jobs/init-db", async (HttpContext context, AppDbContext db) =>
{
    if (!app.Environment.IsDevelopment()) return Results.NotFound();
    await db.Database.MigrateAsync();
    return Results.Ok(new { Message = "Migration complete" });
}).RequireAuthorization("Admin");

app.MapGet("/api/jobs/runs", async (int? page, HttpContext context, JobCatalogService catalog) =>
    Results.Ok(await catalog.HistoryAsync(context.User.FindFirst("sub")!.Value, page ?? 1, context.RequestAborted)))
    .RequireAuthorization();

app.MapGet("/api/jobs/facebook-groups", async (int? page, JobCatalogService catalog) => Results.Ok(await catalog.GroupsAsync(page ?? 1))).RequireAuthorization();

app.MapPost("/api/jobs/search", async (SearchCriteriaDto criteria, JobCatalogService catalog) =>
{
    try { return Results.Ok(await catalog.ReadAsync(criteria)); }
    catch (ScrapeAccessException ex) { return Results.Json(new {code="scrape_access_denied",message=ex.Message}, statusCode:403); }
    catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
}).RequireAuthorization();

app.MapPost("/api/jobs/scrape", async (SearchCriteriaDto criteria, HttpContext context, JobCatalogService catalog) =>
{
    try 
    { 
        var key = context.Request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(key)) key = Guid.NewGuid().ToString();
        return Results.Ok(await catalog.StartAsync(criteria, key, context.User.FindFirst("sub")!.Value, context.User.IsInRole("Admin"))); 
    }
    catch (ScrapeAccessException ex) { return Results.Json(new {code="scrape_access_denied",message=ex.Message}, statusCode:403); }
    catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
}).RequireAuthorization();

app.MapGet("/api/jobs/search/{requestId:guid}", async (Guid requestId, HttpContext context, JobCatalogService catalog) =>
{
    var result = await catalog.StatusAsync(requestId,context.User.FindFirst("sub")!.Value,context.User.IsInRole("Admin"));
    return result == null ? Results.NotFound() : Results.Ok(result);
}).RequireAuthorization();

app.MapPost("/api/jobs/scrape/{id:guid}/retry", async (Guid id, HttpContext context, JobCatalogService catalog) =>
{
    try { return Results.Ok(await catalog.RetryAsync(id,context.User.FindFirst("sub")!.Value,context.User.IsInRole("Admin"))); }
    catch (ScrapeAccessException ex) { return Results.Json(new {code="scrape_access_denied",message=ex.Message}, statusCode:403); }
    catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
}).RequireAuthorization();

app.Run();
