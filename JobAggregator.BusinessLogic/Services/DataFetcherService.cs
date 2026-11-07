using System;
using Microsoft.EntityFrameworkCore;
using JobAggregator.DataAccess.Data;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Amazon.SQS;
using Amazon.SQS.Model;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Services.Interfaces;
using JobAggregator.BusinessLogic.Services.Scrapers;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.BusinessLogic.Services
{
    public class DataFetcherService : IDataFetcherService
    {
        private readonly IS3StorageService _s3StorageService;
        private readonly AppDbContext _db;
        private readonly IAmazonSQS _sqsClient;
        private readonly string _aiQueueUrl;
        private readonly IServiceProvider? _serviceProvider;

        public DataFetcherService(IS3StorageService s3StorageService, IAmazonSQS sqsClient, AppDbContext db, IServiceProvider? serviceProvider = null)
        {
            _s3StorageService = s3StorageService;
            _db = db;
            _sqsClient = sqsClient;
            _aiQueueUrl = Environment.GetEnvironmentVariable("AI_PROCESSING_QUEUE_URL") ?? "";
            _serviceProvider = serviceProvider;
        }

        public class ScrapingPayload
        {
            public SearchCriteriaDto Criteria { get; set; } = new();
        }

        // LUỒNG 2 - CÀO DỮ LIỆU:
        public async Task ProcessScrapingRequestAsync(string rawMessageBody)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var sqsPayload = JsonSerializer.Deserialize<ScrapingPayload>(rawMessageBody, options);
            
            if (sqsPayload == null || sqsPayload.Criteria == null) return;

            var criteria = sqsPayload.Criteria;
            if (!criteria.RequestId.HasValue) throw new InvalidOperationException("Missing persisted run ID.");
            var run = await _db.JobSearchRequests.FindAsync(criteria.RequestId.Value)
                ?? throw new InvalidOperationException("Unknown scrape run.");
            criteria = JsonSerializer.Deserialize<SearchCriteriaDto>(run.CriteriaJson) ?? throw new InvalidOperationException("Invalid persisted criteria.");

            // A recorded raw artifact lets queue retries resume processing without paying for another scrape.
            if (run.RawDataKey != null)
            {
                if (run.Status is "complete" or "partial" or "failed") return;
                await DispatchAIProcessingAsync(criteria, new[] { JsonSerializer.Serialize(new { Kind = "s3-source", Key = run.RawDataKey }) }, Array.Empty<string>(), run.StartedAt);
                return;
            }

            var claimed = await _db.JobSearchRequests.Where(r => r.Id == run.Id && r.Status == "pending")
                .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, "scraping").SetProperty(r => r.StartedAt, DateTime.UtcNow));
            if (claimed == 0) return; // Never silently start a second paid crawl on redelivery.
            await _db.Entry(run).ReloadAsync();
            int maxJobs = criteria.MaxJobs > 0 ? criteria.MaxJobs : 5;
            var sources = (criteria.Sources ?? Array.Empty<string>()).Select(s => s.Trim().ToLowerInvariant()).Distinct().ToList();
            if (sources.Count == 0) sources.Add("vieclam24h");

            string apifyApiKey = Environment.GetEnvironmentVariable("APIFY_API_KEY") ?? "";
            using var apifyClient = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) };

            var scrapedAt = DateTime.UtcNow;
            var results = new System.Collections.Generic.List<string>();
            var errors = new System.Collections.Generic.List<string>();

            foreach (var source in sources)
            {
                try
                {
                    IJobScraperStrategy scraper = source switch
                    {
                        "vieclam24h" => new ViecLam24hScraper(),
                        "facebook" => new FacebookGroupScraper(apifyClient, apifyApiKey, async id => { run.ApifyRunId = id; await _db.SaveChangesAsync(); }),
                        _ => new ApifyFallbackScraper(source, apifyApiKey)
                    };

                    Console.WriteLine($"[ScraperSelected] Request={criteria.RequestId}, Source={source}, Strategy={scraper.GetType().Name}");
                    var scrapedData = await scraper.ScrapeJobsAsJsonAsync(criteria, maxJobs);
                    var key = await _s3StorageService.UploadJsonAsync(scrapedData);
                    run.RawDataKey = key;
                    run.Status = "processing";
                    await _db.SaveChangesAsync();
                    results.Add(JsonSerializer.Serialize(new { Kind = "s3-source", Key = key }));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Scraping Error] Source={source}, Request={criteria.RequestId}: {ex}");
                    errors.Add(ex is FacebookSearchException facebookError
                        ? facebookError.UserMessage
                        : $"Không thể lấy dữ liệu từ {source}. Vui lòng thử lại sau.");
                }
            }

            await DispatchAIProcessingAsync(criteria, results, errors, scrapedAt);
        }

        private async Task DispatchAIProcessingAsync(SearchCriteriaDto criteria, System.Collections.Generic.IEnumerable<string> results, System.Collections.Generic.IEnumerable<string> errors, DateTime? scrapedAt)
        {
            var errorList = errors.ToList();
            var resultList = results.ToList();

            // Nếu có cấu hình SQS (môi trường AWS Production) -> Gửi qua SQS
            if (!string.IsNullOrWhiteSpace(_aiQueueUrl))
            {
                try
                {
                    await _sqsClient.SendMessageAsync(new SendMessageRequest
                    {
                        QueueUrl = _aiQueueUrl,
                        MessageBody = JsonSerializer.Serialize(new { Criteria = criteria, SourceResults = resultList, Errors = errorList, ScrapedAt = scrapedAt })
                    });
                    return;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[SQS Dispatch Notice] Không thể gửi tới SQS: {ex.Message}. Chuyển sang xử lý trực tiếp...");
                }
            }

            // Fallback khi chạy Local: Tự động chạy bóc tách trực tiếp
            if (_serviceProvider != null)
            {
                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var aiProcessor = scope.ServiceProvider.GetRequiredService<IAiJobProcessorService>();
                    var searchService = scope.ServiceProvider.GetRequiredService<IJobSearchService>();

                    foreach (var raw in resultList)
                    {
                        var sourceJson = raw;
                        using var source = JsonDocument.Parse(raw);
                        if (source.RootElement.ValueKind == JsonValueKind.Object &&
                            source.RootElement.TryGetProperty("Kind", out var kind) && kind.GetString() == "s3-source")
                        {
                            var storage = scope.ServiceProvider.GetRequiredService<IS3StorageService>();
                            sourceJson = await storage.DownloadJsonAsync(source.RootElement.GetProperty("Key").GetString()!);
                        }
                        await aiProcessor.ProcessJobDataAsync(sourceJson, criteria, scrapedAt);
                    }

                    await searchService.FinishAsync(criteria.RequestId, errorList.Count > 0 ? string.Join(" ", errorList) : null);
                    Console.WriteLine($"[Local Processing Done] Request {criteria.RequestId} hoàn thành trực tiếp tại Local!");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Local Direct AI Processing Error] {ex}");
                }
            }
        }
    }
}
