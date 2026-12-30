using System.Text.Json;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.Mappings;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using JobAggregator.Application.Catalog.Search;

namespace JobAggregator.Application.Scraping.Processing;

/// <summary>
/// Vieclam24h runs: the scraper already returns structured jobs, so processing only saves them (no model call)
/// and records one receipt per job.
/// </summary>
internal sealed class Vieclam24hScrapeWorkflow(IJobPostRepository repository, IUnitOfWork unitOfWork, ScrapeCatalogWriter catalog,
    IEnumerable<IPlatformFetcher> fetchers, ILoggerFactory? loggers = null) : IScrapeWorkflow
{
    private static readonly JsonSerializerOptions JobJson = new() { PropertyNameCaseInsensitive = true };

    private readonly ILogger _logger = (loggers ?? NullLoggerFactory.Instance).CreateLogger<Vieclam24hScrapeWorkflow>();

    /// <summary>The scraper's payload: the jobs it took and how many list items it read and skipped.</summary>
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

    public Task<string> FetchAsync(ScrapeRun run) =>
        fetchers.Single(fetcher => fetcher.Platform == Platforms.Vieclam24h).FetchAsync(run);

    public async Task<int?> ProcessAsync(string raw, ScrapeRun run, DateTime observedAt)
    {
        var criteria = Vieclam24hScrapeInput.Read(run);
        List<JobPostDto> jobDtos;
        if (raw.TrimStart().StartsWith('['))
        {
            // Raw data stored before the scraper reported its read statistics: a bare job array.
            jobDtos = JsonSerializer.Deserialize<List<JobPostDto>>(raw, JobJson) ?? throw new JsonException("Missing Vieclam24h jobs.");
        }
        else
        {
            var payload = JsonSerializer.Deserialize<Vieclam24hRaw>(raw, JobJson) ?? throw new JsonException("Missing Vieclam24h jobs.");
            jobDtos = payload.Jobs ?? throw new JsonException("Missing Vieclam24h jobs.");
            run.ReadStatsJson = JsonSerializer.Serialize(new
            {
                payload.ItemsRead,
                payload.SkippedExpired,
                payload.SkippedExperience,
                payload.SkippedOutOfCriteria,
                payload.PagesRead
            });
            run.StopReason = string.IsNullOrWhiteSpace(payload.Hint) ? null : payload.Hint;
        }

        var receipts = ScrapeCatalogWriter.ReadReceipts(run);
        run.Status = ScrapeRunStatus.Processing;
        run.FetchedCount = jobDtos.Select(job => job.ExternalId).Distinct().Count();
        var ids = jobDtos.Select(j => j.ExternalId).ToArray();
        var existingIds = await repository.ExistingExternalIdsAsync(Platforms.Vieclam24h, ids);
        var keywordEntity = await catalog.GetOrCreateSearchProfileAsync(criteria.Keyword, criteria.Location,
            criteria.JobType, DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc));

        if (jobDtos.Count > 0)
        {
            var expiryDays = await catalog.GetDefaultExpiryDaysAsync();
            // One row per Platform + ExternalId: a job listed twice in the payload is saved once, with its last version.
            foreach (var jobDto in jobDtos.GroupBy(j => (j.Platform, j.ExternalId)).Select(g => g.Last()))
            {
                if (receipts.ContainsKey(jobDto.ExternalId)) continue;
                var jobEntity = jobDto.ToEntity(keywordEntity.Id);
                jobEntity.LastScrapedAt = observedAt;
                await catalog.SaveJobAsync(jobEntity, expiryDays);
                receipts[jobDto.ExternalId] = jobEntity.Platform == Platforms.Vieclam24h && existingIds.Contains(jobEntity.ExternalId)
                    ? ScrapeOutcomes.Updated : ScrapeOutcomes.Inserted;
                await catalog.RecordProgressAsync(run, receipts, jobEntity.ExternalId, jobEntity.Platform);
            }

            keywordEntity.LastScrapedAt = DateTime.UtcNow;
            keywordEntity.TotalJobsFound = await repository.CountAsync(new JobSearchSpecification(JobSearchQuery.Filters(
                criteria.Keyword, criteria.Location, criteria.JobType, null, [Platforms.Vieclam24h])));
            await repository.UpdateSearchKeywordAsync(keywordEntity);
            await unitOfWork.SaveChangesAsync();
        }

        _logger.LogInformation("Run {RunId}: {JobCount} Vieclam24h jobs saved for keyword {Keyword}",
            run.Id, jobDtos.Count, criteria.Keyword);
        await unitOfWork.SaveChangesAsync();
        return null;
    }
}
