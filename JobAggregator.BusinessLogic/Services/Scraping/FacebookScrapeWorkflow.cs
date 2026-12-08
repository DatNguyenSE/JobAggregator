using JobAggregator.BusinessLogic.Services.Scrapers;
using System.Diagnostics;
using System.Globalization;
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
        return await scraper.ScrapeJobsAsJsonAsync(input,
            input.ReadCap is > 0 ? input.ReadCap.Value : input.MaxJobs > 0 ? input.MaxJobs : 5);
    }

    public async Task<int?> ProcessAsync(string raw, ScrapeRun run, DateTime observedAt)
    {
        var batch = JsonSerializer.Deserialize<FacebookPostBatch>(raw) ?? throw new JsonException("Missing Facebook batch.");
        if (batch.Kind != "facebook-group-posts")
        {
            throw new JsonException("Invalid Facebook batch.");
        }

        var input = FacebookScrapeInput.Read(run);
        // A run without ReadCap predates exact-count selection: keep the old behavior (never stop early).
        var target = input.ReadCap is null ? int.MaxValue : run.RequestedLimit > 0 ? run.RequestedLimit : input.MaxJobs;
        var budget = TimeSpan.FromSeconds(ReadBudgetSeconds());
        var stopwatch = Stopwatch.StartNew();
        var matchesKeyword = FacebookJobKeyword.Build(input.FacebookSearchKeyword).Compile();
        var receipts = ScrapeCatalogWriter.ReadReceipts(run);
        var posts = batch.Posts.Where(p => !string.IsNullOrWhiteSpace(p.Text) || p.ImageUrls.Count > 0)
            .GroupBy(p => p.ExternalId).Select(g => g.Last()).ToList();
        var ids = posts.Select(p => p.ExternalId).ToArray();
        var now = DateTime.UtcNow;
        await db.NonJobVerdicts.Where(v => v.ExpiresAt <= now).ExecuteDeleteAsync();
        // Indexed, bounded lookups; never load all historical jobs into memory.
        var verdictRows = await db.NonJobVerdicts.AsNoTracking()
            .Where(v => v.Platform == "facebook" && ids.Contains(v.ExternalId) && v.ExpiresAt > now)
            .ToListAsync();
        var verdicts = verdictRows.ToLookup(v => v.ExternalId);
        var existing = await db.JobPosts.AsNoTracking().Where(j => j.Platform == "facebook" && ids.Contains(j.ExternalId))
            .Select(j => new JobPost
            {
                ExternalId = j.ExternalId,
                Title = j.Title,
                Roles = j.Roles,
                EmployerName = j.EmployerName,
                JobInfo = j.JobInfo,
                ContentHash = j.ContentHash,
                LastScrapedAt = j.LastScrapedAt,
                ExpiresAt = j.ExpiresAt,
                ExperienceLevel = j.ExperienceLevel,
                SeniorityLevel = j.SeniorityLevel
            })
            .ToDictionaryAsync(j => j.ExternalId);
        var profile = await catalog.GetOrCreateSearchProfileAsync("", "", "", observedAt);
        var expiryDays = await catalog.GetDefaultExpiryDaysAsync();
        run.Status = ScrapeRunStatus.Processing;
        run.FetchedCount = posts.Count;
        await db.SaveChangesAsync();

        var postsById = posts.ToDictionary(p => p.ExternalId);
        var postIds = posts.Select(p => p.ExternalId).ToList();

        async Task<string> Judge(string id)
        {
            var post = postsById[id];
            DateTime? posted = DateTime.TryParse(post.PostedDate, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
                ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc) : null;

            if (posted is { } p)
            {
                if (input.FreshnessCutoff is { } cutoff && p < cutoff)
                    return MatchPolicy.ToOutcome(MatchResult.OutsideWindow)!;
                if (input.MaxAgeCutoff is { } maxAge && p < maxAge)
                    return MatchPolicy.ToOutcome(MatchResult.TooOld)!;
            }

            var hash = FacebookContentHash.Compute(post);
            var verdict = verdicts[id].FirstOrDefault(v => v.ContentHash == hash);
            if (VerdictPolicy.ShouldSkipBedrock(verdict, hash, now)) return ScrapeOutcomes.Rejected;

            existing.TryGetValue(id, out var old);
            if (old != null && (old.ContentHash == hash || old.LastScrapedAt > observedAt))
            {
                var stored = MatchPolicy.Evaluate(now, null, null, posted ?? now, old.ExpiresAt, matchesKeyword(old),
                    old.ExperienceLevel, input.ExperienceLevels, old.SeniorityLevel, input.SeniorityLevels);
                if (stored != MatchResult.Matching) return MatchPolicy.ToOutcome(stored)!;
                await db.JobPosts.Where(j => j.Platform == "facebook" && j.ExternalId == id &&
                    (j.LastScrapedAt == null || j.LastScrapedAt <= observedAt))
                    .ExecuteUpdateAsync(update => update.SetProperty(j => j.LastScrapedAt, observedAt)
                        .SetProperty(j => j.FacebookGroupId, run.FacebookGroupId));
                return ScrapeOutcomes.Unchanged;
            }

            List<JobPostDto> extracted;
            try
            {
                extracted = await new FacebookJobExtractor(bedrock).ExtractAsync(
                    new FacebookPostBatch { Posts = new() { post } }, new SearchCriteriaDto { MaxJobs = 1 });
            }
            catch (Exception ex)
            {
                var code = (ex as Amazon.Runtime.AmazonServiceException)?.ErrorCode;
                var outcome = FacebookPostFailure.FromException(ex);
                Console.WriteLine($"[FacebookExtractionFailed] Run={run.Id}, Post={id}, Outcome={outcome}, Type={ex.GetType().Name}, AwsErrorCode={code}");
                return outcome;
            }

            if (extracted.Count == 0)
            {
                if (VerdictPolicy.ShouldStore(ExtractionAttempt.NoListing()))
                    await StoreVerdictAsync(run, id, hash, now);
                return ScrapeOutcomes.Rejected;
            }

            var entity = extracted[0].ToEntity(profile.Id);
            entity.FacebookGroupId = run.FacebookGroupId;
            entity.ContentHash = hash;
            entity.LastScrapedAt = observedAt;
            // Do not call JobExpiry.Apply here: SaveJobAsync applies it, and applying twice would
            // clear ExpiryIsEstimated. Compute the deadline for evaluation without touching the entity.
            var expiresAt = entity.ExpiresAt ?? DateTime.SpecifyKind(entity.PostedDate, DateTimeKind.Utc).AddDays(expiryDays);
            var result = MatchPolicy.Evaluate(now, null, null, posted ?? entity.PostedDate, expiresAt, matchesKeyword(entity),
                entity.ExperienceLevel, input.ExperienceLevels, entity.SeniorityLevel, input.SeniorityLevels);
            var decision = MatchPolicy.Decide(ExtractionAttempt.WithJob(), result, existing.ContainsKey(id));
            if (decision.SaveToCatalog) await catalog.SaveJobAsync(entity, expiryDays);
            return decision.Outcome ?? ScrapeOutcomes.Rejected;
        }

        var selection = await SelectionLoop.RunAsync(postIds, receipts, new SelectionOptions(target, budget), Judge,
            id => catalog.RecordProgressAsync(run, receipts, id, "facebook"), () => stopwatch.Elapsed);

        run.StopReason = selection.StopHint switch
        {
            SelectionLoop.TargetReached => "target_reached",
            SelectionLoop.TimeLimitReached => "time_limit_reached",
            _ => input.ReadCap is > 0 && batch.SourceItemCount >= input.ReadCap ? "read_cap_reached" : "source_exhausted"
        };
        await db.SaveChangesAsync();
        return batch.SourceItemCount;
    }

    private async Task StoreVerdictAsync(ScrapeRun run, string id, string hash, DateTime now)
    {
        try
        {
            var expires = VerdictPolicy.ExpiryFor(now);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "NonJobVerdicts" ("Platform", "ExternalId", "ContentHash", "CreatedAt", "ExpiresAt")
                VALUES ('facebook', {id}, {hash}, {now}, {expires})
                ON CONFLICT ("Platform", "ExternalId", "ContentHash") DO UPDATE SET "ExpiresAt" = EXCLUDED."ExpiresAt"
                """);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[NonJobVerdictWriteFailed] Run={run.Id}, Post={id}, Type={ex.GetType().Name}");
        }
    }

    private static int ReadBudgetSeconds() =>
        int.TryParse(Environment.GetEnvironmentVariable("SCRAPE_PROCESS_BUDGET_SECONDS"), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var seconds) ? Math.Clamp(seconds, 30, 840) : 780;
}
