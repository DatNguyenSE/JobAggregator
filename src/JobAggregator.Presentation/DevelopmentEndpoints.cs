using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Presentation.Apply;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Swagger;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Presentation;

/// <summary>Routes that exist only on a developer machine. A deployed environment never maps them.</summary>
internal static class DevelopmentEndpoints
{
    public static void MapDevelopmentEndpoints(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment()) return;

        if (LocalCvStorage.IsNeeded(app.Environment)) LocalCvStorage.MapLocalCvUpload(app);

        // On AWS, migrations run in the MigrationFunction after each deploy (docs/adr/0007).
        app.MapPost("/api/jobs/init-db", async (AppDbContext db, CancellationToken ct) =>
        {
            await db.Database.MigrateAsync(ct);
            return Results.Ok(new { Message = "Migration complete" });
        })
        .RequireAuthorization(CognitoAuthentication.AdminPolicy)
        .WithTags(ApiTags.Maintenance)
        .WithSummary("Khởi chạy database migration")
        .WithDescription("Áp dụng các EF Core migration còn chờ vào database của môi trường Development.");
    }
}
