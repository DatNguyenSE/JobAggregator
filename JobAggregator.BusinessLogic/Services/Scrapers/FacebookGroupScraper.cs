using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Mappings;
using JobAggregator.BusinessLogic.Services.Scraping;

namespace JobAggregator.BusinessLogic.Services.Scrapers;

public sealed class FacebookGroupScraper
{
    public const string GroupUrl = "https://www.facebook.com/groups/sinhvientimvieclamthem/";
    public const string ActorId = "apify~facebook-groups-scraper";
    public const string SearchActorId = "scrapysocial~facebook-scraper";
    private readonly HttpClient _client;
    private readonly string _token;
    private readonly Func<string, Task>? _onRunStarted;

    public FacebookGroupScraper(HttpClient client, string token, Func<string, Task>? onRunStarted = null)
    {
        _client = client;
        _onRunStarted = onRunStarted;
        _token = !string.IsNullOrWhiteSpace(token) ? token :
            throw new InvalidOperationException("APIFY_API_KEY is required for Facebook scraping.");
    }

    public async Task<string> ScrapeJobsAsJsonAsync(FacebookScrapeInput criteria, int maxJobs)
    {
        if (maxJobs <= 0) throw new ArgumentOutOfRangeException(nameof(maxJobs));
        var input = BuildInput(criteria, maxJobs);
        var limit = Math.Min(maxJobs, 500);
        var actor = string.IsNullOrWhiteSpace(criteria.FacebookSearchKeyword) ? ActorId : SearchActorId;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(230));
        var cancellation = deadline.Token;
        using var started = await SendAsync(HttpMethod.Post,
            $"acts/{actor}/runs?timeout=180", input, cancellation);
        var run = started.RootElement.GetProperty("data");
        var runId = run.GetProperty("id").GetString() ?? throw new JsonException("Missing Apify run ID.");
        Console.WriteLine($"[FacebookRun] Run={runId}, Actor={actor}");
        if (_onRunStarted != null) await _onRunStarted(runId);
        var status = run.GetProperty("status").GetString();
        var datasetId = run.GetProperty("defaultDatasetId").GetString();
        while (status != "SUCCEEDED")
        {
            if (status is "FAILED" or "ABORTED" or "TIMED-OUT")
                throw new InvalidOperationException($"Facebook Apify run {runId} ended with {status}.");
            await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
            using var polled = await SendAsync(HttpMethod.Get,
                $"actor-runs/{Uri.EscapeDataString(runId)}?waitForFinish=20", null, cancellation);
            var data = polled.RootElement.GetProperty("data");
            status = data.GetProperty("status").GetString();
            datasetId = data.GetProperty("defaultDatasetId").GetString();
        }
        if (string.IsNullOrWhiteSpace(datasetId)) throw new JsonException("Missing Apify dataset ID.");
        var batch = new FacebookPostBatch();
        var seen = new HashSet<string>(criteria.ExcludedExternalIds ?? Array.Empty<string>());
        // Read pagination explicitly, including Apify error records (do not use clean=true).
        var offset = 0;
        while (offset < limit)
        {
            using var dataset = await SendAsync(HttpMethod.Get,
                $"datasets/{Uri.EscapeDataString(datasetId)}/items?format=json&offset={offset}&limit={limit - offset}",
                null, cancellation);
            if (dataset.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("Invalid Apify dataset.");
            var count = dataset.RootElement.GetArrayLength();
            if (count == 0) break;
            foreach (var item in dataset.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("error", out var error))
                {
                    var code = error.ValueKind == JsonValueKind.String ? error.GetString() : "";
                    // Do not echo arbitrary upstream descriptions, URLs or credentials into the UI.
                    throw new FacebookSearchException(runId, code == "no_items" ? "no_items" : "source_error");
                }
                var post = item.ToFacebookPost();
                if (post != null && seen.Add(post.ExternalId)) batch.Posts.Add(post);
            }
            offset += count;
        }
        batch.SourceItemCount = offset;
        Console.WriteLine($"[FacebookDataset] Run={runId}, DatasetItems={offset}, UsablePosts={batch.Posts.Count}, Skipped={offset - batch.Posts.Count}");
        return JsonSerializer.Serialize(batch);
    }

    public static Dictionary<string, object> BuildInput(FacebookScrapeInput criteria, int maxJobs)
    {
        if (maxJobs <= 0) throw new ArgumentOutOfRangeException(nameof(maxJobs));

        var groupUrl = NormalizeGroupUrl(criteria.FacebookGroupUrl);
        var keyword = criteria.FacebookSearchKeyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            var group = new Uri(groupUrl).Segments[^1].TrimEnd('/');
            return new Dictionary<string, object>
            {
                ["endpoint"] = "group-search-posts",
                [group.All(char.IsAsciiDigit) ? "groupId" : "groupName"] = group,
                ["keyword"] = keyword,
                ["maxItems"] = Math.Min(maxJobs, 500),
                ["splitItems"] = true
            };
        }

        var view = criteria.FacebookViewOption ?? "CHRONOLOGICAL";
        if (!new[] { "CHRONOLOGICAL", "RECENT_ACTIVITY", "TOP_POSTS", "CHRONOLOGICAL_LISTINGS" }.Contains(view))
            throw new ArgumentException("Thứ tự sắp xếp bài Facebook không hợp lệ.");
        var input = new Dictionary<string, object>
        {
            ["startUrls"] = new[] { new { url = groupUrl } },
            ["resultsLimit"] = Math.Min(maxJobs, 500),
            ["viewOption"] = view
        };
        if (!string.IsNullOrWhiteSpace(criteria.FacebookOnlyPostsNewerThan))
        {
            if (!DateOnly.TryParseExact(criteria.FacebookOnlyPostsNewerThan, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
                throw new ArgumentException("Ngày lọc Facebook phải có dạng yyyy-MM-dd.");
            // Actor only honours the date filter together with chronological order.
            if (view == "CHRONOLOGICAL") input["onlyPostsNewerThan"] = date.ToString("yyyy-MM-dd");
        }
        return input;
    }

    public static string NormalizeGroupUrl(string? value)
    {
        if (value == null) return GroupUrl;
        var normalized = Services.Scraping.GroupReference.Normalize(value);
        if (normalized != null) return normalized;
        if (Services.Scraping.GroupReference.IsShareLink(value))
            throw new ArgumentException("Đây là link chia sẻ ngắn của Facebook, hệ thống chưa đọc trực tiếp được. Hãy mở link đó trong trình duyệt, đợi trang nhóm hiện ra rồi sao chép địa chỉ trên thanh trình duyệt (dạng facebook.com/groups/...) và dán vào đây.");
        throw new ArgumentException("Vui lòng nhập URL nhóm Facebook hợp lệ: https://www.facebook.com/groups/<id số>/ hoặc https://www.facebook.com/groups/<tên>/ (hoặc chỉ id số của nhóm).");
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, object? body,
        CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(method, "https://api.apify.com/v2/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await _client.SendAsync(request, cancellation);
        // Do not log response bodies or credentials. Failures must reach the request error state.
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
    }
}

public sealed class FacebookSearchException : InvalidOperationException
{
    public string UserMessage { get; }
    public FacebookSearchException(string runId, string code)
        : base($"Facebook group fetch failed: Run={runId}, Code={code}. Check the Apify run log.")
    {
        UserMessage = code == "no_items"
            ? "Apify không đọc được bài đăng trong nhóm Facebook (no_items). Hãy kiểm tra URL nhóm và quyền truy cập công khai."
            : "Apify báo lỗi khi đọc bài đăng trong nhóm Facebook. Hãy kiểm tra log của lượt chạy trên Apify.";
    }
}
