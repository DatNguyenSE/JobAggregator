using JobAggregator.BusinessLogic.Services.Scrapers;
using System.Text.Json;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.BusinessLogic.Mappings;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using JobAggregator.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace JobAggregator.BusinessLogic.Services.Scraping;

internal sealed class FacebookScrapeWorkflow(AppDbContext db, ScrapeCatalogWriter catalog,
    Amazon.BedrockRuntime.IAmazonBedrockRuntime bedrock, IConfiguration configuration) : IScrapeWorkflow
{
    internal const string OutsideSearch = "outside_search";

    public async Task<string> FetchAsync(ScrapeRun run)
    {
        var input = FacebookScrapeInput.Read(run);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var scraper = new FacebookGroupScraper(client, configuration["APIFY_API_KEY"] ?? "", async providerRunId =>
        {
            run.ApifyRunId = providerRunId;
            await db.SaveChangesAsync();
        });
        return await scraper.ScrapeJobsAsJsonAsync(input, input.MaxJobs > 0 ? input.MaxJobs : 5);
    }

    public async Task<int?> ProcessAsync(string raw, ScrapeRun run, DateTime observedAt)
    {
        var batch = JsonSerializer.Deserialize<FacebookPostBatch>(raw) ?? throw new JsonException("Missing Facebook batch.");
        if (batch.Kind != "facebook-group-posts")
        {
            throw new JsonException("Invalid Facebook batch.");
        }

        var keyword = FacebookScrapeInput.Read(run).FacebookSearchKeyword;
        var matchesKeyword = FacebookJobKeyword.Build(keyword).Compile();
        var receipts = ScrapeCatalogWriter.ReadReceipts(run);
        var posts = batch.Posts.Where(p => !string.IsNullOrWhiteSpace(p.Text) || p.ImageUrls.Count > 0)
            .GroupBy(p => p.ExternalId).Select(g => g.Last()).ToList();
        var ids = posts.Select(p => p.ExternalId).ToArray();
        // Indexed, bounded lookup; never load all historical jobs into memory.
        var existing = await db.JobPosts.AsNoTracking().Where(j => j.Platform == "facebook" && ids.Contains(j.ExternalId))
            .Select(j => new JobPost
            {
                ExternalId = j.ExternalId,
                Title = j.Title,
                Roles = j.Roles,
                EmployerName = j.EmployerName,
                JobInfo = j.JobInfo,
                ContentHash = j.ContentHash,
                LastScrapedAt = j.LastScrapedAt
            })
            .ToDictionaryAsync(j => j.ExternalId);
        var profile = await catalog.GetOrCreateSearchProfileAsync("", "", "", observedAt);
        var expiryDays = await catalog.GetDefaultExpiryDaysAsync();
        run.Status = ScrapeRunStatus.Processing;
        run.FetchedCount = posts.Count;
        await db.SaveChangesAsync();
        foreach (var post in posts)
        {
            if (receipts.TryGetValue(post.ExternalId, out var receipt) &&
                receipt is "inserted" or "updated" or "unchanged" or "rejected" or OutsideSearch) continue;
            var hash = FacebookContentHash.Compute(post);
            existing.TryGetValue(post.ExternalId, out var old);
            if (old != null && (old.ContentHash == hash || old.LastScrapedAt > observedAt))
            {
                if (matchesKeyword(old))
                {
                    await db.JobPosts.Where(j => j.Platform == "facebook" && j.ExternalId == post.ExternalId &&
                        (j.LastScrapedAt == null || j.LastScrapedAt <= observedAt))
                        .ExecuteUpdateAsync(update => update.SetProperty(j => j.LastScrapedAt, observedAt)
                            .SetProperty(j => j.FacebookGroupId, run.FacebookGroupId));
                    receipts[post.ExternalId] = "unchanged";
                }
                else
                {
                    receipts[post.ExternalId] = OutsideSearch;
                }
            }
            else
            {
                List<JobPostDto>? extracted = null;
                try
                {
                    extracted = await new FacebookJobExtractor(bedrock).ExtractAsync(
                        new FacebookPostBatch { Posts = new() { post } }, new SearchCriteriaDto { MaxJobs = 1 });
                }
                catch (Exception ex)
                {
                    var code = (ex as Amazon.Runtime.AmazonServiceException)?.ErrorCode;
                    var outcome = FacebookPostFailure.FromException(ex);
                    Console.WriteLine($"[FacebookExtractionFailed] Run={run.Id}, Post={post.ExternalId}, Outcome={outcome}, Type={ex.GetType().Name}, AwsErrorCode={code}");
                    receipts[post.ExternalId] = outcome;
                }
                if (extracted != null)
                {
                    if (extracted.Count == 0)
                    {
                        receipts[post.ExternalId] = "rejected";
                    }
                    else
                    {
                        var entity = extracted[0].ToEntity(profile.Id);
                        if (matchesKeyword(entity))
                        {
                            entity.FacebookGroupId = run.FacebookGroupId;
                            entity.ContentHash = hash;
                            entity.LastScrapedAt = observedAt;
                            await catalog.SaveJobAsync(entity, expiryDays);
                            receipts[post.ExternalId] = old == null ? "inserted" : "updated";
                        }
                        else
                        {
                            receipts[post.ExternalId] = OutsideSearch;
                        }
                    }
                }
            }
            await catalog.RecordProgressAsync(run, receipts, post.ExternalId, "facebook");
        }
        return batch.SourceItemCount;
    }

}
