using Amazon;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.Application.Scraping;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

static class HistoryChecks
{
    public static async Task RunAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=55439;Database=postgres;Username=catalog_test").Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var owner = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        var now = DateTime.UtcNow;
        var group = new FacebookGroup { Id = Guid.NewGuid(), Name = "History test group", CanonicalUrl = "https://www.facebook.com/groups/" + Guid.NewGuid() + "/", CreatedAt = now };
        db.Add(group);
        var runs = Enumerable.Range(0, 23).Select(i => new ScrapeRun {
            Id = Guid.NewGuid(), OwnerId = owner, Platform = "facebook", FacebookGroupId = group.Id,
            CreatedAt = now.AddMinutes(-i), Status = i == 0 ? "failed" : i == 1 ? "partial" : "complete",
            RawDataKey = i == 0 ? "private/raw-key" : null, ApifyRunId = "private-provider-id",
            CriteriaJson = JsonSerializer.Serialize(new { Sources = new[] { "facebook" }, FacebookGroupId = group.Id }),
            RequestedLimit = 20, FetchedCount = i, InsertedCount = i
        }).ToArray();
        db.AddRange(runs);
        // A failed run whose raw data has passed the bucket's retention: nothing left to process again.
        var expiredOwner = Guid.NewGuid().ToString();
        var expired = new ScrapeRun {
            Id = Guid.NewGuid(), OwnerId = expiredOwner, Platform = "facebook", FacebookGroupId = group.Id,
            CreatedAt = now.AddDays(-(ScrapeRunService.RawDataRetentionDays + 1)), Status = "failed",
            RawDataKey = "private/expired-key", RequestedLimit = 20,
            CriteriaJson = JsonSerializer.Serialize(new { Sources = new[] { "facebook" }, FacebookGroupId = group.Id })
        };
        db.Add(expired);
        db.Add(new ScrapeRun { Id = Guid.NewGuid(), OwnerId = other, Platform = "facebook", CreatedAt = now.AddMinutes(1) });
        db.Add(new ScrapeRun { Id = Guid.NewGuid(), OwnerId = null, Platform = "facebook", CreatedAt = now.AddMinutes(2) });
        await db.SaveChangesAsync();
        using var sqs = new NoQueue();
        var runService = CatalogServices.Runs(db, sqs);
        var historyService = CatalogServices.History(db);
        var count = 0;
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); count++; Console.WriteLine("PASS " + label); }
        var first = await historyService.RunsAsync(owner);
        Check(first.Runs.Count == 20 && first.HasMore && first.Page == 1, "History is bounded and paginated");
        Check(first.Runs.Select(r => r.Id).SequenceEqual(runs.Take(20).Select(r => r.Id)), "Newest-first history excludes other and ownerless runs");
        var second = await historyService.RunsAsync(owner, 2);
        Check(second.Runs.Count == 3 && !second.HasMore && !second.Runs.Any(r => first.Runs.Any(x => x.Id == r.Id)), "Next page has no overlap");
        Check((await historyService.RunsAsync(owner, 0)).Page == 1, "Invalid page is bounded");
        Check((await historyService.RunsAsync(Guid.NewGuid().ToString())).Runs.Count == 0, "New user has empty history");
        Check(first.Runs[0].CanRetry && !first.Runs[1].CanRetry && !first.Runs[2].CanRetry, "Retry requires saved raw data and failed or partial status");
        Check(first.Runs[0].GroupName == group.Name, "Group label loaded by join");
        var json = JsonSerializer.Serialize(first);
        Check(!json.Contains("private/raw-key") && !json.Contains("private-provider-id") && !json.Contains(owner), "No internal storage keys, provider IDs or owner claims are exposed");
        Check(await runService.StatusAsync(runs[0].Id, other, false) == null, "Other user cannot open history detail");
        Check((await runService.StatusAsync(runs[0].Id, owner, false))!.CanRetry, "Owner sees retry eligibility in detail");
        Check(!(await historyService.RunsAsync(expiredOwner)).Runs[0].CanRetry
            && !(await runService.StatusAsync(expired.Id, expiredOwner, false))!.CanRetry,
            "Retry is not offered once the raw data has passed its retention");
        Check(sqs.Sends == 0, "History and detail do not enqueue scraping");
        await tx.RollbackAsync();
        Console.WriteLine($"PASS: {count} history checks against isolated PostgreSQL. Test rows rolled back.");
    }
    private sealed class NoQueue() : AmazonSQSClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
    {
        public int Sends;
        public override Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request, CancellationToken cancellationToken = default)
        { Sends++; throw new Exception("History must never send SQS messages"); }
    }
}
