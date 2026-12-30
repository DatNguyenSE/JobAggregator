using JobAggregator.Infrastructure;
using System.Text.Json;
using JobAggregator.Application;
using JobAggregator.Application.Scraping.Processing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Amazon;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.Application.DTOs;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Domain.Entities;
using JobAggregator.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using JobAggregator.Application.Abstractions;

static class CatalogChecks
{
    // The processing step commits through its own connections, so rows are not rolled back. Posts get ids unique to
    // this run so the check also passes on a database that already ran it.
    private static readonly string RunTag = Guid.NewGuid().ToString("N")[..8];
    private static string Id(string name) => $"{name}-{RunTag}";

    public static async Task RunAsync()
    {
        // Dedicated local database only; never use application's configured connection string.
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=127.0.0.1;Port=55439;Database=postgres;Username=catalog_test").Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        var sqs = new FakeSqs();
        var runService = CatalogServices.Runs(db, sqs);
        var searchService = CatalogServices.Search(db);
        var now = DateTime.UtcNow; var owner = Guid.NewGuid().ToString();
        var g1 = new FacebookGroup { Id = Guid.NewGuid(), Name = "test-one", CanonicalUrl = "https://www.facebook.com/groups/" + Guid.NewGuid() + "/", CreatedAt = now };
        var g2 = new FacebookGroup { Id = Guid.NewGuid(), Name = "test-two", CanonicalUrl = "https://www.facebook.com/groups/" + Guid.NewGuid() + "/", CreatedAt = now };
        var key = new SearchKeyword { Id = Guid.NewGuid(), Keyword = "", Location = "", JobType = "", LastScrapedAt = now };
        db.AddRange(g1, g2, key);
        foreach (var pair in new[] { (g1, "Phục vụ"), (g1, "Bếp"), (g2, "Bếp khác nhóm") })
            db.JobPosts.Add(new JobPost { Id = Guid.NewGuid(), SearchKeywordId = key.Id, FacebookGroupId = pair.Item1.Id,
                Title = pair.Item2, Roles = new[] { "phụ bếp" }, SourceUrl = "https://www.facebook.com/groups/test/posts/1/",
                Platform = "facebook", ExternalId = Guid.NewGuid().ToString(), CreatedAt = now.AddDays(-20), PostedDate = now.AddDays(-20) });
        await db.SaveChangesAsync();
        var criteria = new SearchCriteriaDto { Sources = new[] { "facebook" }, FacebookGroupId = g1.Id, PageSize = 1 };
        var first = await searchService.SearchAsync(criteria);
        Check(first.Jobs.Count == 1 && first.HasMore && first.Jobs[0].FacebookGroupId == g1.Id, "Group isolation, old posts visible and bounded pagination");
        criteria.Page = 2; var second = await searchService.SearchAsync(criteria);
        Check(second.Jobs.Count == 1 && second.Jobs[0].Id != first.Jobs[0].Id && !second.HasMore, "Second page is distinct");
        criteria.Page = 1; criteria.Keyword = "phụ bếp";
        Check((await searchService.SearchAsync(criteria)).Jobs.Count == 1, "Role array translates to PostgreSQL search");
        Check(sqs.Sends == 0, "Reading never schedules scraping");
        Environment.SetEnvironmentVariable("SCRAPING_QUEUE_URL", "https://example.invalid/test");
        Environment.SetEnvironmentVariable("AI_PROCESSING_QUEUE_URL", "https://example.invalid/ai-test");
        var scrape = new FacebookScrapeDto { FacebookGroupId = g1.Id, MaxJobs = 3 };
        var token = Guid.NewGuid().ToString();
        var started = await runService.StartAsync(scrape.ToSearchCriteria(), token, owner, true);
        var repeated = await runService.StartAsync(scrape.ToSearchCriteria(), token, owner, true);
        Check(started.RequestId == repeated.RequestId && sqs.Sends == 1, "Idempotent paid scheduling");
        var stored = await db.ScrapeRuns.FindAsync(started.RequestId) ?? throw new Exception("Missing Facebook run");
        using var facebookCriteria = JsonDocument.Parse(stored.CriteriaJson);
        Check(stored.FacebookGroupId == g1.Id &&
            !facebookCriteria.RootElement.TryGetProperty("Keyword", out _) && started.Jobs.Count == 2,
            "Facebook scrape persists group settings and returns the unfiltered group catalog");
        stored.Status = "partial"; stored.RawDataKey = "test/raw.json"; stored.InsertedCount = 1;
        await db.SaveChangesAsync();
        await runService.RetryAsync(stored.Id, owner, true);
        Check(sqs.Sends == 2 && sqs.LastQueue!.Contains("ai-test"), "Retry schedules only AI queue");
        var service = CatalogServices.Finisher(db);
        stored.FailedCount = 0; await service.FinishAsync(stored.Id);
        Check(g1.LastSuccessfulScrapedAt.HasValue, "Successful run updates group timestamp");
        var post = new FacebookRawPost { Text = "hello  world", ImageUrls = new() { "https://scontent.xx.fbcdn.net/a.jpg?token=1" } };
        var hash = FacebookContentHash.Compute(post); post.Text = "hello world"; post.ImageUrls[0] = "https://scontent.xx.fbcdn.net/a.jpg?token=2";
        Check(hash == FacebookContentHash.Compute(post), "Whitespace and expiring image token do not invalidate content");
        post.Text = "changed"; Check(hash != FacebookContentHash.Compute(post), "Changed content invalidates hash");
        var vieclam = await runService.StartAsync(new SearchCriteriaDto
        {
            Sources = ["vieclam24h"], Keyword = "kế toán", MaxJobs = 3
        }, Guid.NewGuid().ToString(), owner, true);
        var vieclamRun = await db.ScrapeRuns.FindAsync(vieclam.RequestId) ?? throw new Exception("Missing run");
        using var vieclamCriteria = JsonDocument.Parse(vieclamRun.CriteriaJson);
        Check(vieclamCriteria.RootElement.GetProperty("Keyword").GetString() == "kế toán",
            "Vieclam24h criteria persist independently");
        Check(!vieclamRun.CriteriaJson.Contains("Facebook", StringComparison.Ordinal) &&
            !stored.CriteriaJson.Contains("JobType", StringComparison.Ordinal), "Persisted inputs contain only source fields");

        var legacyFacebook = new ScrapeRun
        {
            Id = Guid.NewGuid(), Platform = "facebook", FacebookGroupId = g1.Id,
            CriteriaJson = JsonSerializer.Serialize(new { Sources = new[] { "facebook" } }),
            CreatedAt = now, Status = ScrapeRunStatus.Processing
        };
        var keywordRun = new ScrapeRun
        {
            Id = Guid.NewGuid(), Platform = "facebook", FacebookGroupId = g1.Id, RequestedLimit = 3,
            CriteriaJson = JsonSerializer.Serialize(new { Keyword = "thu ngân" }),
            ProcessingResultsJson = JsonSerializer.Serialize(new Dictionary<string, string> { [Id("keyword-off-topic")] = "keyword_mismatch" }),
            CreatedAt = now, Status = ScrapeRunStatus.Processing
        };
        db.ScrapeRuns.AddRange(legacyFacebook, keywordRun);
        await db.SaveChangesAsync();

        var registrations = new ServiceCollection();
        registrations.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        registrations.AddApplication();
        registrations.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["DB_CONNECTION_STRING"] = db.Database.GetConnectionString() }).Build());
        registrations.AddSingleton<IRawDataStorage, FixtureStorage>();
        const string invalidBedrockOutput = "[] []";
        var retryOutput = invalidBedrockOutput;
        using var bedrock = new FakeBedrock
        {
            OutputForPost = text => text switch
            {
                "Tuyển Live Idol" => "[{\"Title\":\"Live Idol\"}]",
                "Tuyển thu ngân ca tối" => retryOutput,
                "Quán tuyển phục vụ" => "[{\"Title\":\"Nhân viên phục vụ\",\"EmployerName\":\"Americano Coffee\"}]",
                "Quán tuyển pha chế" => "[{\"Title\":\"Nhân viên pha chế\",\"JobInfo\":\"Pha cà phê theo công thức\"}]",
                "Văn phòng tuyển kế toán" => "[{\"Title\":\"Kế toán\",\"OtherBenefits\":\"Coffee miễn phí\"}]",
                _ => "[{\"Title\":\"Nhân viên bán hàng\",\"Roles\":[\"Thu ngân\"],\"ContactPhone\":\"0900000001\"}]"
            }
        };
        registrations.AddSingleton<Amazon.BedrockRuntime.IAmazonBedrockRuntime>(bedrock);
        await using var provider = registrations.BuildServiceProvider();
        await using (var scope = provider.CreateAsyncScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>();
            await processor.ProcessAsync(JsonSerializer.Serialize(new { RunId = vieclamRun.Id, RawDataKey = "vieclam.json" }));
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>();
            await processor.ProcessAsync(JsonSerializer.Serialize(new
            {
                Criteria = new { RequestId = legacyFacebook.Id },
                SourceResults = new[] { JsonSerializer.Serialize(new { Kind = "s3-source", Key = "facebook.json" }) }
            }));
        }

        await db.Entry(vieclamRun).ReloadAsync();
        await db.Entry(legacyFacebook).ReloadAsync();
        Check(vieclamRun.Status == ScrapeRunStatus.Complete && legacyFacebook.Status == ScrapeRunStatus.Complete,
            "New Vieclam24h and legacy Facebook queue messages complete through their workflows");
        await using (var scope = provider.CreateAsyncScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>();
            await processor.ProcessAsync(JsonSerializer.Serialize(new { RunId = keywordRun.Id, RawDataKey = "facebook-keyword.json" }));
        }
        await db.Entry(keywordRun).ReloadAsync();
        Check(keywordRun.Status == ScrapeRunStatus.Complete && keywordRun.FetchedCount == 2 && keywordRun.FailedCount == 0 &&
            keywordRun.InsertedCount == 2 && keywordRun.RejectedCount == 0,
            "Report source items and blank rows while saving all valid vacancies from a legacy run" +
            $" (status {keywordRun.Status}, fetched {keywordRun.FetchedCount}, failed {keywordRun.FailedCount}," +
            $" inserted {keywordRun.InsertedCount}, rejected {keywordRun.RejectedCount}, message: {keywordRun.Message})");
        var keywordResults = await runService.StatusAsync(keywordRun.Id, owner, isAdmin: true);
        var matched = await searchService.SearchAsync(new FacebookSearchDto { FacebookGroupId = g1.Id, Keyword = "thu ngân" }.ToSearchCriteria());
        Check(keywordResults?.Jobs.Any(job => job.Title == "Live Idol") == true &&
            matched.Jobs is [{ ContactPhone: "0900000001" }] && bedrock.Calls == 2,
            "Legacy keywords do not filter the scrape catalog but saved-job search still filters by role");

        var search = new FacebookScrapeDto { FacebookGroupId = g2.Id, FacebookSearchKeyword = " thu ngân ", MaxJobs = 3 };
        var startedSearch = await runService.StartAsync(search.ToSearchCriteria(), Guid.NewGuid().ToString(), owner, true);
        var searchRun = await db.ScrapeRuns.FindAsync(startedSearch.RequestId) ?? throw new Exception("Missing Facebook search run");
        using var searchCriteria = JsonDocument.Parse(searchRun.CriteriaJson);
        Check(searchCriteria.RootElement.GetProperty("FacebookSearchKeyword").GetString() == "thu ngân",
            "Facebook search keyword is trimmed and persisted for the worker");
        const string searchRawKey = "facebook-group-search.json";
        searchRun.RawDataKey = searchRawKey;
        await db.SaveChangesAsync();
        await using (var scope = provider.CreateAsyncScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>();
            await processor.ProcessAsync(JsonSerializer.Serialize(new { RunId = searchRun.Id, RawDataKey = searchRawKey }));
        }
        await db.Entry(searchRun).ReloadAsync();
        var searchResults = await runService.StatusAsync(searchRun.Id, owner, isAdmin: true);
        Check(searchRun.Status == ScrapeRunStatus.Partial && searchRun.InsertedCount == 1 && searchRun.FailedCount == 1 &&
            Outcome(searchRun, Id("group-search-failed")) == "failed:multiple_json_arrays" &&
            searchResults?.Jobs.Select(job => job.ExternalId).SequenceEqual([Id("group-search-match")]) == true &&
            await db.JobPosts.AnyAsync(job => job.ExternalId == Id("group-search-off-topic")) &&
            !await db.UserScrapedJobs.AnyAsync(link => db.JobPosts.Any(job => job.Id == link.JobPostId && job.ExternalId == Id("group-search-off-topic"))),
            "Group search links the matching position, stores the off-keyword job unlinked and shows the exact Bedrock failure reason" +
            $" (status {searchRun.Status}, inserted {searchRun.InsertedCount}, failed {searchRun.FailedCount}," +
            $" jobs {string.Join(",", searchResults?.Jobs.Select(job => job.ExternalId) ?? [])}, outcomes: {searchRun.ProcessingResultsJson})");
        retryOutput = "[{\"Title\":\"Thu ngân ca tối\"}]";
        var callsBeforeRetry = bedrock.Calls;
        await runService.RetryAsync(searchRun.Id, owner, true);
        await using (var scope = provider.CreateAsyncScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>();
            await processor.ProcessAsync(JsonSerializer.Serialize(new { RunId = searchRun.Id, RawDataKey = searchRawKey }));
        }
        await db.Entry(searchRun).ReloadAsync();
        Check(searchRun.Status == ScrapeRunStatus.Complete && searchRun.InsertedCount == 2 && searchRun.FailedCount == 0 &&
            !Outcome(searchRun, Id("group-search-failed"))!.StartsWith("failed", StringComparison.Ordinal) &&
            bedrock.Calls == callsBeforeRetry + 1,
            "Retry processes only the failed post and clears its failure reason when it succeeds");
        var coffee = new FacebookScrapeDto { FacebookGroupId = g2.Id, FacebookSearchKeyword = "coffee", MaxJobs = 3 };
        var coffeeRun = await runService.StartAsync(coffee.ToSearchCriteria(), Guid.NewGuid().ToString(), owner, true);
        await using (var scope = provider.CreateAsyncScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>();
            await processor.ProcessAsync(JsonSerializer.Serialize(new { RunId = coffeeRun.RequestId, RawDataKey = "facebook-coffee.json" }));
        }
        var coffeeResults = await runService.StatusAsync(coffeeRun.RequestId!.Value, owner, true);
        var vietnameseResults = await searchService.SearchAsync(new FacebookSearchDto { FacebookGroupId = g2.Id, Keyword = "cà phê" }.ToSearchCriteria());
        Check(coffeeResults?.InsertedCount == 2 && coffeeResults.Jobs.Count == 2 &&
            vietnameseResults.Jobs.Select(job => job.ExternalId).ToHashSet().SetEquals([Id("coffee-employer"), Id("coffee-duties")]) &&
            await db.JobPosts.AnyAsync(job => job.ExternalId == Id("coffee-perk")) &&
            !await db.UserScrapedJobs.AnyAsync(link => db.JobPosts.Any(job => job.Id == link.JobPostId && job.ExternalId == Id("coffee-perk"))),
            "Coffee aliases match employers and duties in PostgreSQL and keep unrelated benefits stored but unlinked");
        Console.WriteLine("PASS: 19 catalog integration checks against isolated PostgreSQL.");
    }

    /// <summary>Per-post outcome code the processing step stored for a run (null when the post was not examined).</summary>
    private static string? Outcome(ScrapeRun run, string externalId) =>
        string.IsNullOrEmpty(run.ProcessingResultsJson) ? null
            : JsonSerializer.Deserialize<Dictionary<string, string>>(run.ProcessingResultsJson)!.GetValueOrDefault(externalId);

    private sealed class FixtureStorage : IRawDataStorage
    {
        // Posts dated yesterday: a fixed date would age past the default expiry and stop counting as valid.
        private static readonly string Recent = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd");

        public Task<string> DownloadJsonAsync(string key) => Task.FromResult(key switch
        {
            "vieclam.json" => "[]",
            "facebook.json" => JsonSerializer.Serialize(new FacebookPostBatch()),
            "facebook-keyword.json" => JsonSerializer.Serialize(new FacebookPostBatch
            {
                SourceItemCount = 3,
                Posts =
                [
                    new() { ExternalId = Id("keyword-off-topic"), Text = "Tuyển Live Idol", PostedDate = Recent },
                    new() { ExternalId = Id("keyword-empty"), Text = "" },
                    new() { ExternalId = Id("keyword-match"), Text = "Tuyển thu ngân", PostedDate = Recent }
                ]
            }),
            "facebook-group-search.json" => JsonSerializer.Serialize(new FacebookPostBatch
            {
                SourceItemCount = 3,
                Posts =
                [
                    new() { ExternalId = Id("group-search-off-topic"), Text = "Tuyển Live Idol", PostedDate = Recent },
                    new() { ExternalId = Id("group-search-match"), Text = "Tuyển thu ngân", PostedDate = Recent },
                    new() { ExternalId = Id("group-search-failed"), Text = "Tuyển thu ngân ca tối", PostedDate = Recent }
                ]
            }),
            "facebook-coffee.json" => JsonSerializer.Serialize(new FacebookPostBatch
            {
                SourceItemCount = 3,
                Posts =
                [
                    new() { ExternalId = Id("coffee-employer"), Text = "Quán tuyển phục vụ", PostedDate = Recent },
                    new() { ExternalId = Id("coffee-duties"), Text = "Quán tuyển pha chế", PostedDate = Recent },
                    new() { ExternalId = Id("coffee-perk"), Text = "Văn phòng tuyển kế toán", PostedDate = Recent }
                ]
            }),
            _ => throw new InvalidOperationException(key)
        });

        public Task<string> UploadJsonAsync(string json) => throw new NotSupportedException();
    }
    private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); Console.WriteLine("PASS " + label); }
    private sealed class FakeSqs() : AmazonSQSClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
    {
        public int Sends; public string? LastQueue;
        public override Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request, CancellationToken cancellationToken = default)
        { Sends++; LastQueue = request.QueueUrl; return Task.FromResult(new SendMessageResponse()); }
    }
}


