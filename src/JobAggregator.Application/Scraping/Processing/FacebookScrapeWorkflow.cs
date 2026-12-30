using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Application.Scraping.Processing;

/// <summary>
/// Facebook runs: reads a group through Apify, then judges the posts one by one until the requested number of
/// matching jobs is found. A post goes to Bedrock only when nothing cheaper decides it: its date, a stored
/// "not a job" verdict, or an unchanged job already in the catalog.
/// </summary>
internal sealed class FacebookScrapeWorkflow(IUnitOfWork unitOfWork, ScrapeCatalogWriter catalog, IJobPostRepository jobs,
    INonJobVerdictRepository verdictStore, ILanguageModel model, IImageLoader images, IEnumerable<IPlatformFetcher> fetchers,
    IRawDataStorage storage, ILoggerFactory? loggers = null) : IScrapeWorkflow
{
    /// <summary>Seconds a run may spend judging posts; overridable for tests and tuning.</summary>
    public const string BudgetVariable = "SCRAPE_PROCESS_BUDGET_SECONDS";

    // Below the 900 s limit of the Lambda function, leaving time to record the result.
    private const int DefaultBudgetSeconds = 780;
    private const int MinBudgetSeconds = 30;
    private const int MaxBudgetSeconds = 840;

    private readonly ILoggerFactory _loggers = loggers ?? NullLoggerFactory.Instance;
    private readonly ILogger _logger = (loggers ?? NullLoggerFactory.Instance).CreateLogger<FacebookScrapeWorkflow>();

    public Task<string> FetchAsync(ScrapeRun run) =>
        fetchers.Single(fetcher => fetcher.Platform == Platforms.Facebook).FetchAsync(run, async providerRunId =>
        {
            run.ApifyRunId = providerRunId;
            await unitOfWork.SaveChangesAsync();
        });

    public async Task<int?> ProcessAsync(string raw, ScrapeRun run, DateTime observedAt)
    {
        var batch = JsonSerializer.Deserialize<FacebookPostBatch>(raw) ?? throw new JsonException("Missing Facebook batch.");
        if (batch.Kind != FacebookPostBatch.BatchKind)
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
        await verdictStore.DeleteExpiredAsync(now);
        // Indexed, bounded lookups; never load all historical jobs into memory.
        var verdictRows = await verdictStore.FindActiveAsync(Platforms.Facebook, ids, now);
        var verdicts = verdictRows.ToLookup(v => v.ExternalId);
        var existing = await jobs.FindMatchFactsAsync(Platforms.Facebook, ids);
        var profile = await catalog.GetOrCreateSearchProfileAsync("", "", "", observedAt);
        var expiryDays = await catalog.GetDefaultExpiryDaysAsync();
        run.Status = ScrapeRunStatus.Processing;
        run.FetchedCount = posts.Count;
        run.ApifyCostUsd = batch.ApifyCostUsd ?? run.ApifyCostUsd;
        await unitOfWork.SaveChangesAsync();

        var postsById = posts.ToDictionary(p => p.ExternalId);
        var postIds = posts.Select(p => p.ExternalId).ToList();
        var extractor = new FacebookJobExtractor(model, images, storage, _loggers.CreateLogger<FacebookJobExtractor>());
        // Every pass over the raw data (a continuation, "Xử lý lại") adds its own model calls to the run's total;
        // the counters are saved with each post's receipt.
        var (inputTokensBefore, outputTokensBefore) = (run.ModelInputTokens, run.ModelOutputTokens);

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
                await jobs.TouchSeenAsync(Platforms.Facebook, id, observedAt, run.FacebookGroupId);
                return ScrapeOutcomes.Unchanged;
            }

            List<JobPostDto> extracted;
            try
            {
                extracted = await extractor.ExtractAsync(
                    new FacebookPostBatch { Posts = new() { post } }, new SearchCriteriaDto { MaxJobs = 1 });
                run.ModelInputTokens = inputTokensBefore + extractor.InputTokens;
                run.ModelOutputTokens = outputTokensBefore + extractor.OutputTokens;
            }
            catch (Exception error)
            {
                // One post that cannot be extracted never fails the run: it gets a failure receipt and can be retried.
                var outcome = FacebookPostFailure.FromException(error);
                _logger.LogWarning(
                    "Run {RunId}: post {PostId} was not extracted ({Outcome}, {ErrorType}, AWS error code {AwsErrorCode})",
                    run.Id, id, outcome, error.GetType().Name, (error as LanguageModelRequestException)?.ErrorCode);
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
            id => catalog.RecordProgressAsync(run, receipts, id, Platforms.Facebook), () => stopwatch.Elapsed);

        run.StopReason = selection.StopHint switch
        {
            SelectionLoop.TargetReached => StopReasons.TargetReached,
            SelectionLoop.TimeLimitReached => StopReasons.TimeLimitReached,
            _ => input.ReadCap is > 0 && batch.SourceItemCount >= input.ReadCap
                ? StopReasons.ReadCapReached
                : StopReasons.SourceExhausted
        };
        await unitOfWork.SaveChangesAsync();
        return batch.SourceItemCount;
    }

    /// <summary>Remembers that this content is not a job, so the next run skips Bedrock for it. Best effort.</summary>
    private async Task StoreVerdictAsync(ScrapeRun run, string id, string hash, DateTime now)
    {
        try
        {
            await verdictStore.RememberAsync(new NonJobVerdict
            {
                Platform = Platforms.Facebook, ExternalId = id, ContentHash = hash, CreatedAt = now,
                ExpiresAt = VerdictPolicy.ExpiryFor(now)
            });
        }
        catch (Exception error)
        {
            _logger.LogWarning(error, "Run {RunId}: the verdict of post {PostId} was not stored", run.Id, id);
        }
    }

    private static int ReadBudgetSeconds() =>
        int.TryParse(Environment.GetEnvironmentVariable(BudgetVariable), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var seconds)
            ? Math.Clamp(seconds, MinBudgetSeconds, MaxBudgetSeconds)
            : DefaultBudgetSeconds;
}
