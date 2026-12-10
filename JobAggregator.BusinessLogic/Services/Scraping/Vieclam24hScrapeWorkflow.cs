using Amazon.ApiGatewayManagementApi;
using Amazon.ApiGatewayManagementApi.Model;
using JobAggregator.BusinessLogic.Services.Scrapers;
using System.Text.Json;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Mappings;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using JobAggregator.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.BusinessLogic.Services.Scraping;
internal sealed class Vieclam24hScrapeWorkflow(AppDbContext db, IJobRepository repository, ScrapeCatalogWriter catalog) : IScrapeWorkflow
{
    private static readonly JsonSerializerOptions JobJson = new() { PropertyNameCaseInsensitive = true };

    private sealed class Vieclam24hRaw
    {
        public string? Kind { get; set; }
        public List<JobPostDto>? Jobs { get; set; }
        public int ItemsRead { get; set; }
        public int SkippedExpired { get; set; }
        public int SkippedExperience { get; set; }
        public int SkippedOutOfCriteria { get; set; }
        public int PagesRead { get; set; }
        public string? Hint { get; set; }
    }

    public Task<string> FetchAsync(ScrapeRun run)
    {
        var input = Vieclam24hScrapeInput.Read(run);
        return new ViecLam24hScraper().ScrapeJobsAsJsonAsync(input, input.MaxJobs > 0 ? input.MaxJobs : 5);
    }

    public async Task<int?> ProcessAsync(string raw, ScrapeRun run, DateTime observedAt)
    {
        var criteria = Vieclam24hScrapeInput.Read(run);
        List<JobPostDto> jobDtos;
        if (raw.TrimStart().StartsWith('['))
        {
            jobDtos = JsonSerializer.Deserialize<List<JobPostDto>>(raw, JobJson) ?? throw new JsonException("Missing Vieclam24h jobs.");
        }
        else
        {
            var payload = JsonSerializer.Deserialize<Vieclam24hRaw>(raw, JobJson) ?? throw new JsonException("Missing Vieclam24h jobs.");
            jobDtos = payload.Jobs ?? throw new JsonException("Missing Vieclam24h jobs.");
            run.ReadStatsJson = JsonSerializer.Serialize(new
            {
                ItemsRead = payload.ItemsRead,
                SkippedExpired = payload.SkippedExpired,
                SkippedExperience = payload.SkippedExperience,
                SkippedOutOfCriteria = payload.SkippedOutOfCriteria,
                PagesRead = payload.PagesRead
            });
            run.StopReason = string.IsNullOrWhiteSpace(payload.Hint) ? null : payload.Hint;
        }
        var receipts = ScrapeCatalogWriter.ReadReceipts(run);
        run.Status = ScrapeRunStatus.Processing;
        run.FetchedCount = jobDtos.Select(job => job.ExternalId).Distinct().Count();
        var ids = jobDtos.Select(j => j.ExternalId).ToArray();
        var existingIds = (await db.JobPosts.AsNoTracking()
            .Where(j => j.Platform.ToLower() == "vieclam24h" && ids.Contains(j.ExternalId))
            .Select(j => new { j.Platform, j.ExternalId }).ToListAsync())
            .Select(j => (j.Platform, j.ExternalId)).ToHashSet();
        var keywordEntity = await catalog.GetOrCreateSearchProfileAsync(criteria.Keyword, criteria.Location,
            criteria.JobType, DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc));

        if (jobDtos.Count > 0)
        {
            var expiryDays = await catalog.GetDefaultExpiryDaysAsync();
            // BƯỚC 6: Gộp trùng theo Platform + ExternalId, chuyển mỗi DTO thành entity rồi gọi repository lưu DB.
            foreach (var jobDto in jobDtos.GroupBy(j => (j.Platform, j.ExternalId)).Select(g => g.Last()))
            {
                if (receipts.ContainsKey(jobDto.ExternalId)) continue;
                var jobEntity = jobDto.ToEntity(keywordEntity.Id);
                jobEntity.LastScrapedAt = observedAt;
                await catalog.SaveJobAsync(jobEntity, expiryDays);
                receipts[jobDto.ExternalId] = existingIds.Contains((jobEntity.Platform, jobEntity.ExternalId))
                    ? "updated" : "inserted";
                await catalog.RecordProgressAsync(run, receipts, jobEntity.ExternalId, jobEntity.Platform);
            }

            keywordEntity.LastScrapedAt = DateTime.UtcNow;
            keywordEntity.TotalJobsFound = await JobSearchQuery.Apply(db.JobPosts, criteria.Keyword,
                criteria.Location, criteria.JobType, null, new[] { "vieclam24h" }).CountAsync();
            await repository.UpdateSearchKeywordAsync(keywordEntity);

            await repository.SaveChangesAsync();
            Console.WriteLine($"[DB Saved] Đã lưu {jobDtos.Count} jobs cho tiêu chí '{criteria.Keyword}' vào DB.");
        }
        else
        {
            Console.WriteLine($"[Scraping] Không có job nào được tìm thấy cho '{criteria.Keyword}'.");
        }

        await db.SaveChangesAsync();
        await NotifyAsync(run.Id);
        return null;
    }

    private async Task NotifyAsync(Guid runId)
    {
        var endpoint = Environment.GetEnvironmentVariable("WEBSOCKET_ENDPOINT");
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return;
        }
        var config = new AmazonApiGatewayManagementApiConfig { ServiceURL = endpoint, RegionEndpoint = Amazon.RegionEndpoint.APSoutheast1 };
        using var client = new AmazonApiGatewayManagementApiClient(config);
        var connectionIds = await repository.GetAllConnectionIdsAsync();

        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var broadcastMessage = JsonSerializer.Serialize(new
        {
            Type = "SEARCH_UPDATED",
            RequestId = runId
        }, options);

        var messageBytes = System.Text.Encoding.UTF8.GetBytes(broadcastMessage);

        foreach (var connId in connectionIds)
        {
            try
            {
                var request = new PostToConnectionRequest
                {
                    ConnectionId = connId,
                    Data = new System.IO.MemoryStream(messageBytes)
                };
                await client.PostToConnectionAsync(request);
            }
            catch (Amazon.ApiGatewayManagementApi.Model.GoneException)
            {
                // User đã tắt trình duyệt nhưng chưa kịp gọi disconnect, xóa rác
                await repository.RemoveConnectionAsync(connId);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Broadcast Error] Lỗi khi gửi cho {connId}: {ex.Message}");
            }
        }
    }
}
