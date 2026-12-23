using Amazon;
using Amazon.Runtime;
using Amazon.SQS;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.BusinessLogic.Services.Scraping;
using JobAggregator.DataAccess;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

/// <summary>Checks for the operational paths: database migration, the stale run sweep and run continuation.</summary>
static class OperationsChecks
{
    private const string Server = "Host=127.0.0.1;Port=55439;Username=catalog_test";
    private static int count;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        count++;
        Console.WriteLine("PASS " + label);
    }

    /// <summary>--continuation: pure decision rules, no database.</summary>
    public static Task ContinuationAsync()
    {
        ScrapeRun Run(string status, string? stop, string? raw = "raw-jobs/facebook/x.json") =>
            new() { Id = Guid.NewGuid(), Platform = "facebook", Status = status, StopReason = stop, RawDataKey = raw, CreatedAt = DateTime.UtcNow };
        Check(ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Partial, "time_limit_reached"), 0, 3),
            "A run stopped by the time budget is continued");
        Check(!ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Partial, "time_limit_reached"), 3, 3),
            "Continuation stops after the maximum number of rounds");
        Check(!ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Partial, "failed"), 0, 3) &&
              !ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Complete, "target_reached"), 0, 3),
            "Failed or complete runs are not continued");
        Check(!ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Partial, "time_limit_reached", raw: null), 0, 3),
            "A run without saved raw data is not continued");
        Check(ScrapeContinuation.MaxContinuations(_ => null) == ScrapeContinuation.DefaultMaxContinuations &&
              ScrapeContinuation.MaxContinuations(_ => "0") == 0 && ScrapeContinuation.MaxContinuations(_ => "99") == 10 &&
              ScrapeContinuation.MaxContinuations(_ => "x") == ScrapeContinuation.DefaultMaxContinuations,
            "SCRAPE_MAX_CONTINUATIONS is read, bounded to 10, and 0 turns continuation off");
        var reopened = Run(ScrapeRunStatus.Partial, "time_limit_reached");
        reopened.CompletedAt = DateTime.UtcNow.AddMinutes(-1);
        var now = DateTime.UtcNow;
        ScrapeContinuation.Reopen(reopened, 2, now);
        Check(reopened.Status == ScrapeRunStatus.Processing && reopened.CompletedAt is null && reopened.StartedAt == now &&
              reopened.Message!.Contains("lần 2"),
            "A continued run is processing again and its stale timer restarts");
        Console.WriteLine($"PASS: {count} continuation checks; no database.");
        return Task.CompletedTask;
    }

    /// <summary>--stale-sweep: closes stuck runs of every owner, leaves recent and finished runs alone.</summary>
    public static async Task StaleSweepAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(Server + ";Database=postgres").Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = DateTime.UtcNow;
        ScrapeRun Run(string owner, string status, int startedMinutesAgo) => new()
        {
            Id = Guid.NewGuid(), OwnerId = owner, Platform = "facebook", Status = status,
            CreatedAt = now.AddMinutes(-startedMinutesAgo - 1), StartedAt = now.AddMinutes(-startedMinutesAgo)
        };
        var a = Guid.NewGuid().ToString(); var b = Guid.NewGuid().ToString();
        var stuckA = Run(a, ScrapeRunStatus.Scraping, JobCatalogService.StaleRunMinutes + 5);
        var stuckB = Run(b, ScrapeRunStatus.Processing, JobCatalogService.StaleRunMinutes + 1);
        var recent = Run(b, ScrapeRunStatus.Processing, JobCatalogService.StaleRunMinutes - 1);
        var done = Run(a, ScrapeRunStatus.Complete, 600);
        db.ScrapeRuns.AddRange(stuckA, stuckB, recent, done);
        await db.SaveChangesAsync();
        using var sqs = new AmazonSQSClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1);
        var catalog = new JobCatalogService(db, sqs, serviceProvider: null);
        var closed = await catalog.CloseStaleRunsAsync(null, now);
        foreach (var run in new[] { stuckA, stuckB, recent, done }) await db.Entry(run).ReloadAsync();
        Check(closed >= 2 && stuckA.Status == ScrapeRunStatus.Failed && stuckB.Status == ScrapeRunStatus.Failed &&
              stuckA.CompletedAt is not null, "The sweep fails stuck runs of every owner");
        Check(recent.Status == ScrapeRunStatus.Processing && done.Status == ScrapeRunStatus.Complete,
            "Recent and finished runs are untouched");
        var again = Run(a, ScrapeRunStatus.Pending, JobCatalogService.StaleRunMinutes + 3);
        var otherOwner = Run(b, ScrapeRunStatus.Pending, JobCatalogService.StaleRunMinutes + 3);
        db.ScrapeRuns.AddRange(again, otherOwner);
        await db.SaveChangesAsync();
        await catalog.CloseStaleRunsAsync(a, now);
        await db.Entry(again).ReloadAsync(); await db.Entry(otherOwner).ReloadAsync();
        Check(again.Status == ScrapeRunStatus.Failed && otherOwner.Status == ScrapeRunStatus.Pending,
            "An owner filter closes only that owner's stuck runs");
        await tx.RollbackAsync();
        Console.WriteLine($"PASS: {count} stale sweep checks against isolated PostgreSQL. Test rows rolled back.");
    }

    /// <summary>--migrator: migrations and the application login on a fresh database, then cleaned up.</summary>
    public static async Task MigratorAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var database = "migrator_check_" + suffix;
        var appUser = "jobagg_app_" + suffix;
        await using (var admin = new NpgsqlConnection(Server + ";Database=postgres"))
        {
            await admin.OpenAsync();
            await new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin).ExecuteNonQueryAsync();
        }
        try
        {
            var owner = Server + ";Database=" + database + ";Pooling=false";
            Check((await DatabaseMigrator.PendingAsync(owner)).Count > 0, "Check-only mode lists the migrations of a fresh database");
            var first = await DatabaseMigrator.RunAsync(owner, appUser, "first-password");
            Check(first.Applied.Count > 0 && first.Pending.Count == 0, "A fresh database gets every migration");
            var second = await DatabaseMigrator.RunAsync(owner, appUser, "rotated-password");
            Check(second.Applied.Count == 0 && second.Pending.Count == 0 && (await DatabaseMigrator.PendingAsync(owner)).Count == 0,
                "Running again applies nothing and only updates the login");

            await using var app = new NpgsqlConnection(Server.Replace("catalog_test", appUser) + ";Database=" + database + ";Pooling=false");
            await app.OpenAsync();
            await new NpgsqlCommand("SELECT count(*) FROM \"JobPosts\"", app).ExecuteScalarAsync();
            Check(true, "The application login can read the tables");
            try
            {
                await new NpgsqlCommand("CREATE TABLE schema_change_attempt (id int)", app).ExecuteNonQueryAsync();
                Check(false, "The application login cannot change the schema");
            }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.InsufficientPrivilege)
            {
                Check(true, "The application login cannot change the schema");
            }
            try
            {
                await DatabaseMigrator.RunAsync(owner, "Robert'); DROP TABLE x;--", "p");
                Check(false, "Unsafe role names are rejected");
            }
            catch (ArgumentException)
            {
                Check(true, "Unsafe role names are rejected");
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(Server + ";Database=postgres;Pooling=false");
            await admin.OpenAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", admin).ExecuteNonQueryAsync();
            await new NpgsqlCommand($"DROP ROLE IF EXISTS \"{appUser}\"", admin).ExecuteNonQueryAsync();
        }
        Console.WriteLine($"PASS: {count} migrator checks on a throwaway database. Database and role dropped.");
    }
}
