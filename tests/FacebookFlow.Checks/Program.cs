using System.Net;
using System.Text.Json;
using Amazon;
using Amazon.Runtime;
using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Application.Common;
using JobAggregator.Application.Scraping;
using JobAggregator.Application.Scraping.Processing;
using JobAggregator.Infrastructure.Persistence.Repositories;
using JobAggregator.Infrastructure.Scraping;
using JobAggregator.Infrastructure.Ai;

if (args.Contains("--image-staging")) { await ImageStagingChecks.RunAsync(); return; }
if (args.Contains("--continuation")) { await OperationsChecks.ContinuationAsync(); return; }
if (args.Contains("--stale-sweep")) { await OperationsChecks.StaleSweepAsync(); return; }
if (args.Contains("--migrator")) { await OperationsChecks.MigratorAsync(); return; }
if (args.Contains("--fetch-split")) { await FetchSplitChecks.RunAsync(); return; }
if (args.Contains("--history")) { await HistoryChecks.RunAsync(); return; }
if (args.Contains("--pro")) { await ProChecks.RunAsync(); return; }
if (args.Contains("--catalog")) { await CatalogChecks.RunAsync(); return; }
if (args.Contains("--levels")) { await LevelFilterChecks.RunAsync(); return; }
if (args.Contains("--profile-filter")) { await ProfileFilterChecks.RunAsync(); return; }
if (args.Contains("--job-status")) { await JobStatusChecks.RunAsync(); return; }
if (args.Contains("--apply-contact")) { await ApplyContactChecks.RunAsync(); return; }
if (args.Contains("--apply-email")) { await ApplyEmailChecks.RunAsync(); return; }
if (args.Length is 2 or 3 && args[0] == "--replay")
{

    var raw = JsonSerializer.Deserialize<FacebookPostBatch>(await File.ReadAllTextAsync(args[1]))!;
    using var realBedrock = new AmazonBedrockRuntimeClient(RegionEndpoint.APSoutheast1);
    var extracted = await new FacebookJobExtractor(new BedrockLanguageModel(realBedrock), new FacebookImageLoader()).ExtractAsync(raw,
        new() { MaxJobs = Math.Max(1, raw.Posts.Count) });
    Console.WriteLine($"Replay: {raw.Posts.Count} posts -> {extracted.Count} listings. No database writes.");
    if (args.Length == 3)
    {
        var matches = FacebookJobKeyword.Build(args[2]).Compile();
        Console.WriteLine($"Listings matching the Facebook keyword: {extracted.Count(job => matches(job.ToEntity(Guid.Empty)))}.");
    }
    foreach (var item in extracted) Console.WriteLine($"Listing: {item.Title}");
    return;
}

if (args.FirstOrDefault() == "--live")
{
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    var input = new FacebookScrapeInput
    {
        FacebookGroupUrl = args.ElementAtOrDefault(1),
        FacebookSearchKeyword = args.ElementAtOrDefault(2)
    };
    var result = await new FacebookGroupScraper(http, Environment.GetEnvironmentVariable("APIFY_API_KEY") ?? "")
        .ScrapeJobsAsJsonAsync(input, 3);
    var batch = JsonSerializer.Deserialize<FacebookPostBatch>(result)!;
    Console.WriteLine($"Live Apify: {batch.Posts.Count}/{batch.SourceItemCount} posts mapped; {batch.Posts.Count(x => x.ImageUrls.Count > 0)} with images.");
    if (input.FacebookSearchKeyword is { } keyword)
        Console.WriteLine($"Posts containing the search phrase: {batch.Posts.Count(post => post.Text.Contains(keyword, StringComparison.OrdinalIgnoreCase))}");
    return;
}

int checks = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; }
async Task Fails(Func<Task> work, string name)
{
    try { await work(); } catch { checks++; return; }
    throw new Exception("Expected failure: " + name);
}
const string fixture = """
[{"url":"https://www.facebook.com/groups/350588362041550/posts/123/?tracking=1","legacyId":"123","time":"2026-09-11T10:00:00Z","text":"Tuyển nhân viên","media":[{"__typename":"Photo","image":{"uri":"https://scontent.xx.fbcdn.net/banner.jpg"}}],"user":{"profilePicture":"https://scontent.xx.fbcdn.net/avatar.jpg"}},
 {"url":"https://www.facebook.com/groups/350588362041550/posts/123/","time":"2026-09-11T10:00:00Z","text":"duplicate"},
 {"url":"https://www.facebook.com/groups/350588362041550/posts/124/","text":""}]
""";
// A feed scrape of the sample group; each check changes only the field it is about.
FacebookScrapeInput Feed() => new() { FacebookGroupUrl = Samples.GroupUrl };
var handler = new ApifyHandler(fixture);
using var client = new HttpClient(handler);
var scraper = new FacebookGroupScraper(client, "test-token");
var batchResult = JsonSerializer.Deserialize<FacebookPostBatch>(await scraper.ScrapeJobsAsJsonAsync(Feed(), 3))!;
Check(batchResult.SourceItemCount == 3 && batchResult.Posts.Count == 1, "Count all source items and skip duplicates and empty posts without timestamps");
using var customClient = new HttpClient(new ApifyHandler(fixture, expectedUrl: "https://www.facebook.com/groups/custom-group/"));
await new FacebookGroupScraper(customClient, "test-token").ScrapeJobsAsJsonAsync(
    new() { FacebookGroupUrl = " https://m.facebook.com/groups/custom-group/?ref=share " }, 3);
Check(true, "Custom group URL reaches Apify with tracking removed");
foreach (var invalid in new[] { null, "", "https://facebook.com.evil.com/groups/test/", "https://www.facebook.com/groups/test/posts/123/", "https://www.facebook.com/groups/test/search/?q=java", "http://facebook.com/groups/test/" })
    await Fails(() => scraper.ScrapeJobsAsJsonAsync(new() { FacebookGroupUrl = invalid }, 3), "Reject a missing or invalid group URL");
var feedInput = FacebookGroupInput.Build(Feed(), 3);
Check(!feedInput.ContainsKey("searchGroupKeyword"), "Feed crawl omits keyword");
Check(!feedInput.ContainsKey("searchGroupYear"), "Feed crawl omits search year");
var numericSearch = FacebookGroupInput.Build(new()
{
    FacebookGroupUrl = "https://www.facebook.com/groups/558952182482387",
    FacebookSearchKeyword = " thu ngân "
}, 3);
Check((string)numericSearch["groupId"] == "558952182482387" && (string)numericSearch["keyword"] == "thu ngân"
    && !numericSearch.ContainsKey("startUrls"), "Group search takes numeric ID and keyword rather than a feed URL");
const string searchFixture = """
[{"id":"123","url":"https://www.facebook.com/groups/custom-group/posts/123/","text":"Tuyển thu ngân","createdAt":1795178781,
"media":[{"type":"Photo","image":{"uri":"https://scontent.xx.fbcdn.net/banner.jpg"}}]}]
""";
using var searchClient = new HttpClient(new ApifyHandler(searchFixture, expectedUrl: "custom-group", expectedKeyword: "thu ngân"));
var keywordBatch = JsonSerializer.Deserialize<FacebookPostBatch>(await new FacebookGroupScraper(searchClient, "test-token")
    .ScrapeJobsAsJsonAsync(new()
    {
        FacebookGroupUrl = "https://www.facebook.com/groups/custom-group/",
        FacebookSearchKeyword = "thu ngân"
    }, 3))!;
Check(keywordBatch.SourceItemCount == 1 && keywordBatch.Posts is [{ ExternalId: "123" } searched] &&
    searched.PostedDate == DateTimeOffset.FromUnixTimeSeconds(1795178781).UtcDateTime.ToString("O") &&
    searched.ImageUrls.Count == 1, "Search actor rows keep original ID, Unix publication time and images");
var emptyHandler = new ApifyHandler("[]");
using var emptyClient = new HttpClient(emptyHandler);
var emptyBatch = JsonSerializer.Deserialize<FacebookPostBatch>(
    await new FacebookGroupScraper(emptyClient, "test-token").ScrapeJobsAsJsonAsync(Feed(), 3))!;
Check(emptyBatch.Posts.Count == 0 && emptyHandler.Runs == 1, "Empty group feed finishes without starting a second run");
var post = batchResult.Posts[0];
Check(post.ExternalId == "123" && !post.SourceUrl.Contains('?'), "Stable ID and canonical URL");
Check(JobAggregator.Application.Scraping.GroupProvinceInference.Infer("Việc Làm Vinhomes Grand Park Quận 9 , Thủ Đức") == "TP.HCM", "Group province from name: Thủ Đức");
Check(JobAggregator.Application.Scraping.GroupProvinceInference.Infer("Việc làm Hà Nội 24h") == "Hà Nội", "Group province from name: Hà Nội");
Check(JobAggregator.Application.Scraping.GroupProvinceInference.Infer("Nhóm tuyển dụng toàn quốc") == null, "Group province unknown stays null");
Check(JobAggregator.Application.Scraping.GroupNameResolver.ParseTitle("<html><title>Việc Làm &amp; Nhà Trọ</title>") == "Việc Làm & Nhà Trọ", "Group name parsed from title");
Check(JobAggregator.Application.Scraping.GroupNameResolver.ParseTitle("<title>Facebook</title>") == null, "Generic Facebook title is ignored");
Check(post.ImageUrls.Count == 1 && post.ImageUrls[0].EndsWith("banner.jpg"), "Only post media, no avatars");
Check(FacebookJobExtractor.NeedsVision(post), "Short text with image uses Vision");
Check(FacebookJobExtractor.NeedsVision(new() { ImageUrls = post.ImageUrls }), "Image-only uses Vision");
Check(!FacebookJobExtractor.NeedsVision(new() { Text = new string('x', 151) + " lương", ImageUrls = post.ImageUrls }), "Rich text skips Vision");
Check(!FacebookJobExtractor.NeedsVision(new() { Text = "Tuyển gấp" }), "No images uses text");
Check(!FacebookPostMappingExtensions.IsFacebookImageUrl("https://scontent.xx.fbcdn.net.attacker.com/a"), "Block misleading CDN host");
Check(!FacebookPostMappingExtensions.IsFacebookImageUrl("http://127.0.0.1/a"), "Block private image URL");
var excluded = JsonSerializer.Deserialize<FacebookPostBatch>(await scraper.ScrapeJobsAsJsonAsync(Feed() with { ExcludedExternalIds = ["123"] }, 3))!;
Check(excluded.Posts.Count == 0, "Exclude previously found post IDs");
using var failed = new HttpClient(new ApifyHandler(fixture, "FAILED"));
await Fails(() => new FacebookGroupScraper(failed, "test-token").ScrapeJobsAsJsonAsync(Feed(), 3), "Actor failure propagated");
using var bad = new HttpClient(new ApifyHandler("[{\"error\":\"private group\"}]"));
await Fails(() => new FacebookGroupScraper(bad, "test-token").ScrapeJobsAsJsonAsync(Feed(), 3), "Dataset error propagated");
var inputWithFilters = JsonSerializer.SerializeToElement(FacebookGroupInput.Build(new()
{
    FacebookGroupUrl = "https://www.facebook.com/groups/558952182482387/",
    FacebookViewOption = "CHRONOLOGICAL",
    FacebookOnlyPostsNewerThan = "2026-09-01"
}, 10));
Check(inputWithFilters.GetProperty("onlyPostsNewerThan").GetString() == "2026-09-01" &&
    inputWithFilters.GetProperty("viewOption").GetString() == "CHRONOLOGICAL", "Date and sorting reach actor");
Check(!feedInput.ContainsKey("onlyPostsNewerThan"), "Omit empty optional date");
foreach (var invalidCriteria in new[]
{
    Feed() with { FacebookViewOption = "MARKETPLACE" },
    Feed() with { FacebookOnlyPostsNewerThan = "2026-02-30" }
})
{
    // The group URL is valid here, so only the filter can be what is rejected.
    var rejected = false;
    try { FacebookGroupInput.Build(invalidCriteria, 5); }
    catch (ScrapeValidationException) { rejected = true; }
    Check(rejected, "Reject invalid actor filters");
}
var blockedHandler = new ApifyHandler("[{\"url\":\"https://www.facebook.com/api/graphql/\",\"error\":\"no_items\",\"errorDescription\":\"Empty or private data for provided input\"}]");
using var blockedClient = new HttpClient(blockedHandler);
var reportedBlocked = false;
try
{
    await new FacebookGroupScraper(blockedClient, "test-token").ScrapeJobsAsJsonAsync(Feed(), 3);
}
catch (FacebookSearchException ex)
{
    reportedBlocked = ex.UserMessage.Contains("no_items") && ex.Message.Contains("run1");
}
Check(reportedBlocked && blockedHandler.Runs == 1, "Succeeded run with no_items stays a diagnostic failure, no feed fallback");
using var bedrock = new FakeBedrock();
var extractor = new FacebookJobExtractor(new BedrockLanguageModel(bedrock), new FacebookImageLoader());
post.ImageUrls.Clear();
var jobs = await extractor.ExtractAsync(new() { Posts = new() { post, post, new() } }, new());
Check(jobs.Count == 1 && bedrock.Calls == 1, "Extract once, skip duplicate and empty posts");
Check(bedrock.SourceJson.Contains("Tuyển nhân viên", StringComparison.Ordinal), "Send Vietnamese diacritics directly in the model input");
Check(jobs[0].Platform == "facebook" && jobs[0].ExternalId == "123" && jobs[0].PostedDate == post.PostedDate && jobs[0].SourceUrl == post.SourceUrl, "Override model-generated metadata");
bedrock.Output = "[]";
Check((await extractor.ExtractAsync(new() { Posts = new() { post } }, new())).Count == 0, "Non-job output ignored");
bedrock.Output = "Based on the post, here is the result:\n" + "[{\"Title\":\"Phục vụ [part-time]\",\"Locations\":[{\"Province\":\"HCM\"}]}]" + "\nEnd of result.";
Check((await extractor.ExtractAsync(new() { Posts = new() { post } }, new()))[0].Title == "Phục vụ [part-time]", "Prose-wrapped JSON preserves nested arrays and brackets in text");
bedrock.Output = "Based on the post, no matching job.\n[]";
Check((await extractor.ExtractAsync(new() { Posts = new() { post } }, new())).Count == 0, "Prose-wrapped empty result");
bedrock.Output = new string((char)96, 3) + "json\n[{\"Title\":\"Phục vụ\"}]\n" + new string((char)96, 3);
Check((await extractor.ExtractAsync(new() { Posts = new() { post } }, new())).Count == 1, "Markdown JSON");
foreach (var invalidOutput in new[] { "[{\"Title\":\"unfinished", "[null]", "[] []" })
{
    bedrock.Output = invalidOutput;
    await Fails(() => extractor.ExtractAsync(new() { Posts = new() { post } }, new()), "Reject malformed or ambiguous model output");
}
bedrock.Output = "[{\"Title\":\"Phụ bếp\",\"SalaryInfo\":\"7 triệu\",\"Vacancies\":2,\"Locations\":[{\"Province\":\"HCM\"}]},{\"Title\":\"Phục vụ\",\"SalaryInfo\":\"8 triệu\",\"Vacancies\":3,\"Locations\":[{\"Province\":\"HCM\"}]}]";
var combined = await extractor.ExtractAsync(new() { Posts = new() { post } }, new());
Check(combined.Count == 1 && combined[0].Title == "Phụ bếp / Phục vụ", "Multiple roles become one listing per source post");
Check(combined[0].SalaryInfo!.Contains("Phụ bếp: 7 triệu") && combined[0].SalaryInfo!.Contains("Phục vụ: 8 triệu"), "Preserve role-specific salaries");
Check(combined[0].Locations.Count == 1 && combined[0].JobInfo.Contains("Phụ bếp: 2"), "Deduplicate addresses and preserve role headcounts");
Check(combined[0].ExternalId == post.ExternalId && combined[0].SourceUrl == post.SourceUrl, "Merged roles retain authoritative source identity");
bedrock.Output = "invalid JSON";
await Fails(() => extractor.ExtractAsync(new() { Posts = new() { post } }, new()), "Invalid model output propagated");
bedrock.Output = "[{\"Title\":\"Nhân viên bán bánh\",\"Location\":\"Quận 3, TP. Hồ Chí Minh\",\"ContactPhone\":\"0900000001\"}]";
var vietnamese = (await extractor.ExtractAsync(new() { Posts = [post] }, new())).Single();
Check(vietnamese.Title == "Nhân viên bán bánh" && vietnamese.Location == "Quận 3, TP. Hồ Chí Minh" &&
    vietnamese.ContactPhone == "0900000001", "Preserve Vietnamese accents and leading zero in phone");
bedrock.Output = "[{\"Title\":\"Part-time cashier\",\"SalaryInfo\":\"VND 30,000 per hour\"}]";
var english = (await extractor.ExtractAsync(new() { Posts = [post] }, new())).Single();
Check(english.Title == "Part-time cashier" && english.SalaryInfo == "VND 30,000 per hour",
    "Preserve English output and salary units");
bedrock.FinishReason = StopReason.FindValue("max_tokens");
await Fails(() => extractor.ExtractAsync(new() { Posts = [post] }, new()), "Reject truncated Converse responses");
bedrock.FinishReason = StopReason.FindValue("end_turn");
using var imageHttp = new HttpClient(new ImageHandler());
using var visionBedrock = new FakeBedrock { ExpectImage = true };
var vision = new FacebookJobExtractor(new BedrockLanguageModel(visionBedrock), new FacebookImageLoader(imageHttp));
var imagePost = new FacebookRawPost { ExternalId = "image", SourceUrl = post.SourceUrl,
    PostedDate = post.PostedDate, ImageUrls = new() { "https://scontent.xx.fbcdn.net/banner.jpg" } };
Check((await vision.ExtractAsync(new() { Posts = new() { imagePost } }, new())).Count == 1, "Image-only JPEG compression and multimodal payload");
imagePost.Text = "Tuyển gấp, xem ảnh";
Check((await vision.ExtractAsync(new() { Posts = new() { imagePost } }, new())).Count == 1, "Short caption and banner payload");
imagePost.ImageUrls[0] = "https://localhost/private";
await Fails(() => vision.ExtractAsync(new() { Posts = new() { imagePost } }, new()), "Unsafe image URL fails before download");
Console.WriteLine($"PASS: {checks} Facebook flow checks.");

static class Samples
{
    /// <summary>A canonical group URL for the checks. The scraper has no default group: a run always names one.</summary>
    public const string GroupUrl = "https://www.facebook.com/groups/sinhvientimvieclamthem/";
}

sealed class ApifyHandler(string dataset, string finalStatus = "SUCCEEDED", string expectedUrl = Samples.GroupUrl,
    string? expectedKeyword = null) : HttpMessageHandler
{
    public int Requests;
    public int Runs;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Requests++;
        if (request.Headers.Authorization?.ToString() != "Bearer test-token" || request.RequestUri!.Query.Contains("token="))
            throw new Exception("Incorrect token transport");
        string json;
        if (request.Method == HttpMethod.Post)
        {
            Runs++;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            if (expectedKeyword is not null)
            {
                if (!request.RequestUri.AbsolutePath.Contains(FacebookGroupScraper.SearchActorId) ||
                    body.RootElement.GetProperty("endpoint").GetString() != "group-search-posts" ||
                    body.RootElement.GetProperty("groupName").GetString() != expectedUrl ||
                    body.RootElement.GetProperty("keyword").GetString() != expectedKeyword ||
                    body.RootElement.GetProperty("maxItems").GetInt32() != 3 ||
                    !body.RootElement.GetProperty("splitItems").GetBoolean())
                    throw new Exception("Wrong group search input");
            }
            else if (!request.RequestUri.AbsolutePath.Contains(FacebookGroupScraper.ActorId) ||
                body.RootElement.GetProperty("startUrls")[0].GetProperty("url").GetString() != expectedUrl ||
                body.RootElement.TryGetProperty("searchGroupKeyword", out _) ||
                body.RootElement.TryGetProperty("searchGroupYear", out _) ||
                body.RootElement.GetProperty("resultsLimit").GetInt32() != 3 ||
                body.RootElement.GetProperty("viewOption").GetString() != "CHRONOLOGICAL") throw new Exception("Wrong actor input");
            json = "{\"data\":{\"id\":\"run1\",\"defaultDatasetId\":\"ds1\",\"status\":\"RUNNING\"}}";
        }
        else if (request.RequestUri.AbsolutePath.Contains("actor-runs"))
            json = JsonSerializer.Serialize(new { data = new { id = "run1", defaultDatasetId = "ds1", status = finalStatus } });
        else json = request.RequestUri.Query.Contains("offset=0&") ? dataset : "[]";
        return new(HttpStatusCode.OK) { Content = new StringContent(json) };
    }
}

sealed class FakeBedrock() : AmazonBedrockRuntimeClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
{
    public int Calls;
    public bool ExpectImage;
    public string Output = "[{\"Title\":\"Nhân viên\",\"Platform\":\"wrong\",\"ExternalId\":\"invented\"}]";
    public Func<string, string>? OutputForPost;
    public string SourceJson = "";
    public StopReason FinishReason = StopReason.FindValue("end_turn");

    public override Task<ConverseResponse> ConverseAsync(ConverseRequest request, CancellationToken cancellationToken = default)
    {
        Calls++;
        if (request.ModelId != "apac.amazon.nova-lite-v1:0" ||
            request.Messages.Single().Role != ConversationRole.User ||
            request.System.Single().Text != FacebookJobExtractor.ExtractionPrompt)
            throw new Exception("Unexpected Nova Lite request");

        var content = request.Messages.Single().Content;
        SourceJson = content.Single(block => block.Text is not null).Text;
        using var source = JsonDocument.Parse(SourceJson);
        if (!source.RootElement.TryGetProperty("PostText", out var postText))
            throw new Exception("Missing source text");
        var images = content.Where(block => block.Image is not null).ToList();
        if (images.Count != (ExpectImage ? 1 : 0))
            throw new Exception("Unexpected number of images");
        foreach (var block in images)
        {
            using var image = SixLabors.ImageSharp.Image.Load(block.Image.Source.Bytes);
            if (block.Image.Format != ImageFormat.Jpeg || image.Width > 1024 || image.Height > 1024)
                throw new Exception("Invalid compressed image");
        }

        return Task.FromResult(new ConverseResponse
        {
            StopReason = FinishReason,
            Output = new ConverseOutput
            {
                Message = new Message { Role = ConversationRole.Assistant,
                    Content = [new ContentBlock { Text = OutputForPost?.Invoke(postText.GetString() ?? "") ?? Output }] }
            }
        });
    }
}

sealed class ImageHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgb24>(1500, 1100);
        using var buffer = new MemoryStream();
        image.Save(buffer, new SixLabors.ImageSharp.Formats.Png.PngEncoder());
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(buffer.ToArray()) });
    }
}

