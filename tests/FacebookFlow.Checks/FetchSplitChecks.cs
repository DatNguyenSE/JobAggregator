using JobAggregator.Infrastructure;
using System.Collections.Concurrent;
using System.Text.Json;
using Amazon;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.Application;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Scraping;
using JobAggregator.Application.Scraping.Fetching;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Domain.Entities;
using JobAggregator.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Scraping;
using JobAggregator.Infrastructure.Messaging;

/// <summary>
/// The fetch step runs without the database: the scraping queue message carries the run's platform and criteria, and the
/// result (raw data key or error) goes to the AI queue, where the processing step records the run's status.
/// HTTP, S3, SQS and Bedrock are faked. The first part needs no database; the second needs the isolated PostgreSQL on
/// port 55439.
/// </summary>
static class FetchSplitChecks
{
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }

    const string AiQueue = "https://example.invalid/ai-queue";
    const string Connection = "Host=127.0.0.1;Port=55439;Database=postgres;Username=catalog_test";

    public static async Task RunAsync()
    {
        Environment.SetEnvironmentVariable("AI_PROCESSING_QUEUE_URL", AiQueue);
        try
        {
            await FetchServiceAsync();
            await FacebookFetcherAsync();
            await UserApiAsync();
            await StaleRunsAsync();
            await ProcessingAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable("AI_PROCESSING_QUEUE_URL", null);
            Environment.SetEnvironmentVariable("SCRAPING_QUEUE_URL", null);
        }

        Console.WriteLine($"PASS: {checks} fetch split checks; fake HTTP, S3, SQS and Bedrock, no AWS calls.");
    }

    static string Message(Guid runId, string? platform = null, string? criteria = null) =>
        JsonSerializer.Serialize(new { RunId = runId, Platform = platform, CriteriaJson = criteria });

    static async Task FetchServiceAsync()
    {
        var runId = Guid.NewGuid();
        var storage = new MemoryStorage();
        var sqs = new FakeSqs();
        var fetcher = new FakeFetcher("vieclam24h") { Result = "[{\"Title\":\"x\"}]" };
        var service = new ScrapeFetchService(storage, new SqsMessageQueue(sqs), [fetcher, new FakeFetcher("facebook")]);
        const string criteria = "{\"Keyword\":\"ke toan\",\"MaxJobs\":3}";

        Check(await service.TryProcessAsync(Message(runId, "vieclam24h", criteria)), "A message with platform and criteria is handled without the database");
        Check(fetcher.Runs.Count == 1 && fetcher.Runs[0].Id == runId && fetcher.Runs[0].Platform == "vieclam24h" &&
              fetcher.Runs[0].CriteriaJson == criteria, "The fetcher receives the run id, platform and criteria from the message");
        var key = storage.Json.Keys.Single();
        Check(storage.Json[key] == fetcher.Result && sqs.Sent.Count == 1 && sqs.Sent[0].Queue == AiQueue,
            "The raw data is stored and one message goes to the AI queue");
        using (var sent = JsonDocument.Parse(sqs.Sent[0].Body))
        {
            var root = sent.RootElement;
            Check(root.GetProperty("RunId").GetGuid() == runId && root.GetProperty("RawDataKey").GetString() == key &&
                  root.GetProperty("ScrapedAt").GetDateTime() > DateTime.UtcNow.AddMinutes(-1) &&
                  root.GetProperty("Errors").ValueKind == JsonValueKind.Null,
                "The AI queue message carries the run id, the raw data key and when it was read");
        }

        sqs.Sent.Clear(); fetcher.Runs.Clear();
        Check(!await service.TryProcessAsync(Message(runId)) && fetcher.Runs.Count == 0 && sqs.Sent.Count == 0,
            "A message that only carries a run id is left for the database path");
        Check(!await service.TryProcessAsync(Message(runId, "vieclam24h")) && !await service.TryProcessAsync(Message(runId, criteria: criteria)),
            "A message with only one of platform and criteria is also left for the database path");

        var facebookFailure = new FakeFetcher("facebook") { Failure = new FacebookSearchException("run1", "no_items") };
        sqs.Sent.Clear();
        Check(await new ScrapeFetchService(storage, new SqsMessageQueue(sqs), [facebookFailure]).TryProcessAsync(Message(runId, "facebook", "{}")),
            "A failed fetch is still handled");
        using (var failed = JsonDocument.Parse(sqs.Sent.Single().Body))
        {
            var errors = failed.RootElement.GetProperty("Errors");
            Check(errors.GetArrayLength() == 1 && errors[0].GetString() == ((FacebookSearchException)facebookFailure.Failure!).UserMessage &&
                  failed.RootElement.GetProperty("RawDataKey").ValueKind == JsonValueKind.Null,
                "A Facebook failure reports its user-facing text and no raw data key");
        }

        sqs.Sent.Clear();
        await new ScrapeFetchService(storage, new SqsMessageQueue(sqs), [new FakeFetcher("vieclam24h") { Failure = new HttpRequestException("boom") }])
            .TryProcessAsync(Message(runId, "vieclam24h", criteria));
        using (var generic = JsonDocument.Parse(sqs.Sent.Single().Body))
            Check(generic.RootElement.GetProperty("Errors")[0].GetString() == "Không thể lấy dữ liệu từ vieclam24h. Vui lòng thử lại sau.",
                "Any other failure reports the generic message for the platform");

        sqs.Sent.Clear();
        var brokenStorage = new MemoryStorage { FailUpload = true };
        await new ScrapeFetchService(brokenStorage, new SqsMessageQueue(sqs), [new FakeFetcher("vieclam24h") { Result = "[]" }])
            .TryProcessAsync(Message(runId, "vieclam24h", criteria));
        Check(sqs.Sent.Count == 1 && sqs.Sent[0].Body.Contains("Errors") && !sqs.Sent[0].Body.Contains("raw-jobs"),
            "If the raw data cannot be stored the run is reported as failed");

        Check(await Throws<InvalidOperationException>(() => new ScrapeFetchService(storage, new SqsMessageQueue(sqs), [fetcher]).TryProcessAsync(Message(runId, "unknown", "{}"))),
            "An unknown platform throws so the queue retries and finally dead-letters the message");

        var failingSqs = new FakeSqs { Fail = true };
        Check(await Throws<InvalidOperationException>(() => new ScrapeFetchService(storage, new SqsMessageQueue(failingSqs), [fetcher]).TryProcessAsync(Message(runId, "vieclam24h", criteria))),
            "If the result cannot be queued the error propagates so the message is retried");

        Environment.SetEnvironmentVariable("AI_PROCESSING_QUEUE_URL", null);
        fetcher.Runs.Clear();
        Check(await Throws<InvalidOperationException>(() => service.TryProcessAsync(Message(runId, "vieclam24h", criteria))) && fetcher.Runs.Count == 0,
            "A missing AI queue setting fails before any fetching starts");
        Environment.SetEnvironmentVariable("AI_PROCESSING_QUEUE_URL", AiQueue);
    }

    static async Task FacebookFetcherAsync()
    {
        const string dataset = """
            [{"url":"https://www.facebook.com/groups/350588362041550/posts/123/","legacyId":"123","time":"2026-09-11T10:00:00Z","text":"Tuyển nhân viên","media":[{"__typename":"Photo","image":{"uri":"https://scontent.xx.fbcdn.net/banner.jpg"}}]}]
            """;
        var storage = new MemoryStorage();
        using var apify = new HttpClient(new ApifyHandler(dataset));
        using var images = new HttpClient(new ImageHandler());
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["APIFY_API_KEY"] = "test-token" }).Build();
        var runId = Guid.NewGuid();
        string? providerRun = null;
        var raw = await new FacebookFetcher(configuration, storage, apify, images).FetchAsync(new ScrapeRun
        {
            Id = runId, Platform = "facebook",
            CriteriaJson = JsonSerializer.Serialize(new FacebookScrapeInput { FacebookGroupUrl = Samples.GroupUrl, ReadCap = 3 }),
        }, id => { providerRun = id; return Task.CompletedTask; });
        var batch = JsonSerializer.Deserialize<FacebookPostBatch>(raw)!;
        Check(batch.Posts.Count == 1 && batch.Posts[0].ExternalId.Length > 0, "The Facebook fetcher reads the group from the run's criteria alone");
        Check(providerRun == "run1", "The Apify run id is reported to the caller instead of being written to the database");
        Check(batch.Posts[0].ImageKeys.Count == 1 && storage.Images.ContainsKey(batch.Posts[0].ImageKeys[0]) && storage.Images.Keys.All(key => key.Contains(runId.ToString("N"))),
            "Vision images are staged under the run while the fetch still has internet");
    }

    static async Task UserApiAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(Connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        var owner = "fetch-split-" + Guid.NewGuid();
        var runs = new List<Guid>();
        try
        {
            Environment.SetEnvironmentVariable("SCRAPING_QUEUE_URL", "https://example.invalid/scraping-queue");
            var sqs = new FakeSqs();
            var runService = CatalogServices.Runs(db, sqs);
            var started = await runService.StartAsync(new SearchCriteriaDto { Sources = ["vieclam24h"], Keyword = "kế toán", MaxJobs = 3 },
                Guid.NewGuid().ToString(), owner, true);
            runs.Add(started.RequestId!.Value);
            var run = await db.ScrapeRuns.AsNoTracking().SingleAsync(r => r.Id == started.RequestId);
            Check(run.Status == ScrapeRunStatus.Scraping && run.StartedAt is not null,
                "With a queue the User API marks the run scraping itself, since the fetch step cannot");
            using (var body = JsonDocument.Parse(sqs.Sent.Single().Body))
                Check(sqs.Sent.Single().Queue == "https://example.invalid/scraping-queue" &&
                      body.RootElement.GetProperty("RunId").GetGuid() == run.Id &&
                      body.RootElement.GetProperty("Platform").GetString() == "vieclam24h" &&
                      body.RootElement.GetProperty("CriteriaJson").GetString() == run.CriteriaJson,
                    "The scraping message carries the run id, platform and the stored criteria");

            await db.ScrapeRuns.Where(r => r.Id == run.Id).ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, ScrapeRunStatus.Complete));
            sqs.Sent.Clear();
            var facebook = await runService.StartAsync(new SearchCriteriaDto { Sources = ["facebook"], FacebookGroupUrl = "https://www.facebook.com/groups/fetch-split-" + Guid.NewGuid().ToString("N") + "/",
                    FacebookViewOption = "TOP_POSTS", MaxJobs = 4 }, Guid.NewGuid().ToString(), owner, true);
            runs.Add(facebook.RequestId!.Value);
            var facebookRun = await db.ScrapeRuns.AsNoTracking().SingleAsync(r => r.Id == facebook.RequestId);
            using (var body = JsonDocument.Parse(sqs.Sent.Single().Body))
                Check(body.RootElement.GetProperty("Platform").GetString() == "facebook" &&
                      body.RootElement.GetProperty("CriteriaJson").GetString() == facebookRun.CriteriaJson &&
                      JsonSerializer.Deserialize<FacebookScrapeInput>(body.RootElement.GetProperty("CriteriaJson").GetString()!)!.ReadCap > 0,
                    "A Facebook message carries everything the fetcher needs, including the read cap");

            // Local mode: no queue, the in-process fetcher claims the run from the database as before.
            await db.ScrapeRuns.Where(r => r.Id == facebookRun.Id).ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, ScrapeRunStatus.Complete));
            Environment.SetEnvironmentVariable("SCRAPING_QUEUE_URL", null);
            var local = new RecordingFetcher();
            var provider = new ServiceCollection().AddSingleton<IDataFetcherService>(local).BuildServiceProvider();
            var localStart = await CatalogServices.Runs(db, sqs, provider).StartAsync(
                new SearchCriteriaDto { Sources = ["vieclam24h"], Keyword = "kế toán", MaxJobs = 2 }, Guid.NewGuid().ToString(), owner, true);
            runs.Add(localStart.RequestId!.Value);
            for (var wait = 0; wait < 40 && local.Bodies.IsEmpty; wait++) await Task.Delay(50);
            var localRun = await db.ScrapeRuns.AsNoTracking().SingleAsync(r => r.Id == localStart.RequestId);
            using var localBody = JsonDocument.Parse(local.Bodies.Single());
            Check(localRun.Status == ScrapeRunStatus.Pending && localRun.StartedAt is null && local.Bodies.Count == 1 &&
                  localBody.RootElement.GetProperty("RunId").GetGuid() == localRun.Id &&
                  localBody.RootElement.GetProperty("Platform").ValueKind == JsonValueKind.Null &&
                  localBody.RootElement.GetProperty("CriteriaJson").ValueKind == JsonValueKind.Null,
                "Without a queue the run stays pending and the in-process fetcher gets only the run id");
        }
        finally
        {
            await db.ScrapeRuns.Where(r => r.OwnerId == owner).ExecuteDeleteAsync();
        }
    }

    static async Task StaleRunsAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(Connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        var owner = "stale-" + Guid.NewGuid();
        try
        {
            Environment.SetEnvironmentVariable("SCRAPING_QUEUE_URL", "https://example.invalid/scraping-queue");
            var now = DateTime.UtcNow;
            ScrapeRun Old(string status, DateTime created, DateTime? started) => new()
            {
                Id = Guid.NewGuid(), OwnerId = owner, Platform = "vieclam24h", CriteriaJson = "{}", RequestedLimit = 1,
                CreatedAt = created, StartedAt = started, Status = status,
            };
            var scraping = Old(ScrapeRunStatus.Scraping, now.AddMinutes(-40), now.AddMinutes(-(ScrapeRunService.StaleRunMinutes + 1)));
            var pending = Old(ScrapeRunStatus.Pending, now.AddMinutes(-(ScrapeRunService.StaleRunMinutes + 5)), null);
            var other = "stale-other-" + Guid.NewGuid();
            var strangers = Old(ScrapeRunStatus.Processing, now.AddMinutes(-90), now.AddMinutes(-80));
            strangers.OwnerId = other;
            db.ScrapeRuns.AddRange(scraping, pending, strangers);
            await db.SaveChangesAsync();
            var runService = CatalogServices.Runs(db, new FakeSqs());
            var criteria = new SearchCriteriaDto { Sources = ["vieclam24h"], Keyword = "kế toán", MaxJobs = 1 };

            var started = await runService.StartAsync(criteria, Guid.NewGuid().ToString(), owner, true);
            var expired = await db.ScrapeRuns.AsNoTracking().Where(r => r.Id == scraping.Id || r.Id == pending.Id).ToListAsync();
            Check(expired.All(r => r.Status == ScrapeRunStatus.Failed && r.CompletedAt is not null && r.Message!.Contains("hết thời gian")),
                $"Starting a run closes this account's runs older than {ScrapeRunService.StaleRunMinutes} minutes (a pending run counts from its creation)");
            // One shared sweep that every new run moves an hour later: starting a run closes every account's stuck runs.
            Check((await db.ScrapeRuns.AsNoTracking().SingleAsync(r => r.Id == strangers.Id)).Status == ScrapeRunStatus.Failed,
                "Another account's stuck run is closed too");

            await db.ScrapeRuns.Where(r => r.Id == started.RequestId).ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, ScrapeRunStatus.Complete));
            var fresh = Old(ScrapeRunStatus.Processing, now.AddMinutes(-30), now.AddMinutes(-(ScrapeRunService.StaleRunMinutes - 1)));
            db.ScrapeRuns.Add(fresh);
            await db.SaveChangesAsync();
            Check(await Throws<InvalidOperationException>(() => runService.StartAsync(criteria, Guid.NewGuid().ToString(), owner, true)) &&
                  (await db.ScrapeRuns.AsNoTracking().SingleAsync(r => r.Id == fresh.Id)).Status == ScrapeRunStatus.Processing,
                $"A run started {ScrapeRunService.StaleRunMinutes - 1} minutes ago still blocks a new one and is not touched");
        }
        finally
        {
            await db.ScrapeRuns.Where(r => r.OwnerId == owner || (r.OwnerId != null && r.OwnerId.StartsWith("stale-other-"))).ExecuteDeleteAsync();
            Environment.SetEnvironmentVariable("SCRAPING_QUEUE_URL", null);
        }
    }

    static async Task ProcessingAsync()
    {
        var registrations = new ServiceCollection();
        registrations.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        registrations.AddApplication();
        registrations.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["DB_CONNECTION_STRING"] = Connection }).Build());
        registrations.AddSingleton<IRawDataStorage>(new EmptyBatchStorage());
        await using var provider = registrations.BuildServiceProvider();
        var owner = "fetch-split-" + Guid.NewGuid();
        var ids = new List<Guid>();
        async Task<Guid> NewRun(string status)
        {
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var run = new ScrapeRun
            {
                Id = Guid.NewGuid(), OwnerId = owner, Platform = "vieclam24h", RequestedLimit = 3, CreatedAt = DateTime.UtcNow, StartedAt = DateTime.UtcNow,
                Status = status, CriteriaJson = JsonSerializer.Serialize(new Vieclam24hScrapeInput { Keyword = "kế toán", MaxJobs = 3 }),
            };
            db.ScrapeRuns.Add(run);
            await db.SaveChangesAsync();
            ids.Add(run.Id);
            return run.Id;
        }
        async Task<ScrapeRun> Load(Guid id)
        {
            await using var scope = provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ScrapeRuns.AsNoTracking().SingleAsync(r => r.Id == id);
        }
        async Task Process(string body)
        {
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IScrapeProcessingService>().ProcessAsync(body);
        }

        try
        {
            var success = await NewRun(ScrapeRunStatus.Scraping);
            await Process(JsonSerializer.Serialize(new { RunId = success, RawDataKey = "raw-jobs/facebook/abc.json", ScrapedAt = DateTime.UtcNow }));
            var processed = await Load(success);
            Check(processed.RawDataKey == "raw-jobs/facebook/abc.json" && processed.Status is ScrapeRunStatus.Complete or ScrapeRunStatus.Partial,
                "The processing step records the raw data key the fetch step no longer writes, then finishes the run");

            var failed = await NewRun(ScrapeRunStatus.Scraping);
            await Process(JsonSerializer.Serialize(new { RunId = failed, Errors = new[] { "Apify báo lỗi khi đọc bài đăng trong nhóm Facebook." } }));
            var failedRun = await Load(failed);
            Check(failedRun.Status == ScrapeRunStatus.Failed && failedRun.Message == "Apify báo lỗi khi đọc bài đăng trong nhóm Facebook." && failedRun.RawDataKey is null && failedRun.CompletedAt is not null,
                "An error message from the fetch step fails the run with the text the user sees");

            var finished = await NewRun(ScrapeRunStatus.Complete);
            await Process(JsonSerializer.Serialize(new { RunId = finished, Errors = new[] { "late" } }));
            Check((await Load(finished)).Status == ScrapeRunStatus.Complete, "A late error never overwrites a finished run");
        }
        finally
        {
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().ScrapeRuns.Where(r => r.OwnerId == owner).ExecuteDeleteAsync();
        }
    }

    static async Task<bool> Throws<T>(Func<Task> action) where T : Exception
    {
        try { await action(); return false; }
        catch (T) { return true; }
    }

    sealed class FakeFetcher(string platform) : IPlatformFetcher
    {
        public string Platform => platform;
        public readonly List<ScrapeRun> Runs = [];
        public string Result = "{}";
        public Exception? Failure;
        public Task<string> FetchAsync(ScrapeRun run, Func<string, Task>? onProviderRunStarted = null)
        {
            Runs.Add(run);
            if (Failure is not null) throw Failure;
            return Task.FromResult(Result);
        }
    }

    sealed class RecordingFetcher : IDataFetcherService
    {
        public readonly ConcurrentBag<string> Bodies = [];
        public Task ProcessScrapingRequestAsync(string rawMessageBody) { Bodies.Add(rawMessageBody); return Task.CompletedTask; }
    }

    sealed class MemoryStorage : IRawDataStorage
    {
        public readonly ConcurrentDictionary<string, string> Json = new();
        public readonly ConcurrentDictionary<string, byte[]> Images = new();
        public bool FailUpload;
        public Task<string> UploadJsonAsync(string json)
        {
            if (FailUpload) throw new IOException("upload failed");
            var key = $"raw-jobs/facebook/{Guid.NewGuid():N}.json";
            Json[key] = json;
            return Task.FromResult(key);
        }
        public Task<string> DownloadJsonAsync(string key) => Task.FromResult(Json[key]);
        public Task<string> UploadImageAsync(Guid runId, byte[] jpeg)
        {
            var key = $"raw-images/{runId:N}/{Guid.NewGuid():N}.jpg";
            Images[key] = jpeg;
            return Task.FromResult(key);
        }
        public Task<byte[]> DownloadImageAsync(string key) => Task.FromResult(Images[key]);
    }

    sealed class EmptyBatchStorage : IRawDataStorage
    {
        public Task<string> UploadJsonAsync(string json) => throw new NotSupportedException();
        public Task<string> DownloadJsonAsync(string key) => Task.FromResult("[]");
    }

    sealed class FakeSqs() : AmazonSQSClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
    {
        public readonly List<(string Queue, string Body)> Sent = [];
        public bool Fail;
        public override Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new InvalidOperationException("queue unavailable");
            Sent.Add((request.QueueUrl, request.MessageBody));
            return Task.FromResult(new SendMessageResponse());
        }
    }
}
