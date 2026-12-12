using Amazon;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

/// <summary>Per-account "applied"/"rejected" marks and the search filter on them. Run with --job-status.</summary>
static class JobStatusChecks
{
    public static async Task RunAsync()
    {
        // Dedicated local database only; never the application's configured connection string.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=55439;Database=postgres;Username=catalog_test").Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var count = 0;
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); count++; Console.WriteLine("PASS " + label); }

        var now = DateTime.UtcNow;
        AppUser User(AppUserStatus status = AppUserStatus.Active) => new()
        {
            Id = Guid.NewGuid(), CognitoSub = Guid.NewGuid().ToString(), Status = status, CreatedAt = now, UpdatedAt = now
        };
        var alice = User(); var bob = User(); var locked = User(AppUserStatus.Suspended);
        db.AppUsers.AddRange(alice, bob, locked);
        var keyword = new SearchKeyword { Id = Guid.NewGuid(), Keyword = "status-check-" + Guid.NewGuid() };
        db.SearchKeywords.Add(keyword);
        // A unique title word keeps these rows apart from anything else in the test database.
        var tag = "statustag" + Guid.NewGuid().ToString("N")[..8];
        var jobs = Enumerable.Range(0, 5).Select(i => new JobPost
        {
            Id = Guid.NewGuid(), Platform = "vieclam24h", ExternalId = "status_" + Guid.NewGuid(), SourceUrl = "https://example.test/" + i,
            SearchKeywordId = keyword.Id, Title = $"{tag} việc {i}", PostedDate = now.AddMinutes(-i), CreatedAt = now
        }).ToArray();
        db.JobPosts.AddRange(jobs);
        await db.SaveChangesAsync();

        var statuses = new JobUserStatusService(db);
        Check(await statuses.SetAsync(alice.CognitoSub, jobs[0].Id, "applied") == JobStatusChange.Saved, "Mark applied");
        Check(await statuses.SetAsync(alice.CognitoSub, jobs[1].Id, " Rejected ") == JobStatusChange.Saved, "Mark rejected, trimmed and any case");
        Check(await statuses.SetAsync(alice.CognitoSub, jobs[2].Id, "applied") == JobStatusChange.Saved, "Mark a third job");
        Check(await statuses.SetAsync(alice.CognitoSub, jobs[2].Id, "rejected") == JobStatusChange.Saved, "Change a mark");
        Check(await db.UserJobStatuses.CountAsync(r => r.AppUserId == alice.Id && r.JobPostId == jobs[2].Id) == 1,
            "Changing a mark keeps one row");
        Check(await statuses.SetAsync(alice.CognitoSub, jobs[2].Id, null) == JobStatusChange.Cleared, "Clear a mark");
        Check(await statuses.SetAsync(alice.CognitoSub, jobs[2].Id, null) == JobStatusChange.Cleared, "Clearing twice is harmless");
        Check(await statuses.SetAsync(alice.CognitoSub, jobs[0].Id, "interview") == JobStatusChange.InvalidStatus, "Unknown status refused");
        Check(await statuses.SetAsync(alice.CognitoSub, Guid.NewGuid(), "applied") == JobStatusChange.JobNotFound, "Unknown job refused");
        Check(await statuses.SetAsync(locked.CognitoSub, jobs[0].Id, "applied") == JobStatusChange.AccountInactive, "Suspended account refused");
        Check(await statuses.SetAsync("", jobs[0].Id, "applied") == JobStatusChange.AccountInactive, "Missing identity refused");
        Check(await statuses.SetAsync(bob.CognitoSub, jobs[0].Id, "rejected") == JobStatusChange.Saved, "Another account marks the same job");

        using var sqs = new NoQueue();
        var catalog = new JobCatalogService(db, sqs, serviceProvider: null);
        SearchCriteriaDto Search(params string[] wanted) => new()
        {
            Sources = ["vieclam24h"], Keyword = tag, PageSize = 2, IncludeExpired = true, UserStatuses = wanted
        };
        async Task<List<JobPostDto>> All(string? sub, params string[] wanted)
        {
            var found = new List<JobPostDto>();
            for (var page = 1; page < 10; page++)
            {
                var criteria = Search(wanted); criteria.Page = page;
                var result = await catalog.ReadAsync(criteria, sub);
                found.AddRange(result.Jobs);
                if (!result.HasMore) break;
            }
            return found;
        }

        var aliceAll = await All(alice.CognitoSub);
        Check(aliceAll.Count == 5, "No filter returns every job");
        Check(aliceAll.Single(j => j.Id == jobs[0].Id).UserStatus == "applied" &&
              aliceAll.Single(j => j.Id == jobs[1].Id).UserStatus == "rejected" &&
              aliceAll.Single(j => j.Id == jobs[2].Id).UserStatus == null, "Each job carries the caller's own mark");
        var bobAll = await All(bob.CognitoSub);
        Check(bobAll.Single(j => j.Id == jobs[0].Id).UserStatus == "rejected" && bobAll.Count(j => j.UserStatus != null) == 1,
            "Marks are private to each account");
        Check((await All(null)).All(j => j.UserStatus == null), "Without identity no mark is shown");

        var unmarked = await All(alice.CognitoSub, "none");
        Check(unmarked.Count == 3 && unmarked.All(j => j.UserStatus == null), "Filter none hides marked jobs across pages");
        Check((await All(alice.CognitoSub, "applied")).Select(j => j.Id).SequenceEqual([jobs[0].Id]), "Filter applied");
        var notRejected = await All(alice.CognitoSub, "none", "applied");
        Check(notRejected.Count == 4 && notRejected.All(j => j.Id != jobs[1].Id), "Filter none + applied hides only rejected");
        Check((await All(alice.CognitoSub, "none", "applied", "rejected")).Count == 5, "Every value keeps every job");
        Check((await All(null, "none")).Count == 5 && (await All(null, "applied")).Count == 0,
            "Without identity every job counts as unmarked");
        var firstPage = await catalog.ReadAsync(Search("none"), alice.CognitoSub);
        Check(firstPage.Jobs.Count == 2 && firstPage.HasMore, "Filtered page stays full and reports more");

        var threw = false;
        try { await catalog.ReadAsync(Search("maybe"), alice.CognitoSub); } catch (ArgumentException) { threw = true; }
        Check(threw, "Unknown filter value is a bad request");

        var detail = await catalog.GetJobAsync(jobs[1].Id, default, alice.CognitoSub);
        Check(detail?.UserStatus == "rejected", "Detail carries the caller's mark");
        Check((await catalog.GetJobAsync(jobs[1].Id))?.UserStatus == null, "Detail without identity has no mark");

        db.JobPosts.Remove(jobs[0]);
        await db.SaveChangesAsync();
        Check(!await db.UserJobStatuses.AnyAsync(r => r.JobPostId == jobs[0].Id), "Deleting a job removes its marks (cascade)");
        Check(sqs.Sends == 0, "Marks and searches never enqueue scraping");

        await tx.RollbackAsync();
        Console.WriteLine($"PASS: {count} job status checks against isolated PostgreSQL. Test rows rolled back.");
    }

    private sealed class NoQueue() : AmazonSQSClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
    {
        public int Sends;
        public override Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request, CancellationToken cancellationToken = default)
        { Sends++; throw new Exception("Job status checks must never send SQS messages"); }
    }
}
