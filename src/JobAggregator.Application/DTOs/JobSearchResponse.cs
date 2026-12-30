using JobAggregator.Application.Scraping;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.DTOs;

/// <summary>A page of stored jobs, and, when it answers for a scrape run, that run's status and progress.</summary>
public class JobSearchResponse
{
    public int Page { get; set; } = 1;
    public bool HasMore { get; set; }
    public bool CanRetry { get; set; }
    public int FetchedCount { get; set; }
    public int InsertedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int UnchangedCount { get; set; }
    public int RejectedCount { get; set; }
    public int FailedCount { get; set; }
    public Guid? FacebookGroupId { get; set; }
    public Guid? RequestId { get; set; }
    public List<JobPostDto> Jobs { get; set; } = new();
    /// <summary>Jobs this run matched, in the order they were found, so the UI can show them one by one.</summary>
    public List<JobPostDto> RunJobs { get; set; } = new();
    public int RequestedCount { get; set; }
    public int MissingCount => Math.Max(0, RequestedCount - Jobs.Count);
    public string Status { get; set; } = ScrapeRunStatus.Complete;
    /// <summary>True while the run is in progress; the client keeps polling.</summary>
    public bool IsScraping => ScrapeRunStatus.IsActive(Status);
    public string? Message { get; set; }
    public int TargetCount { get; set; }
    public int MatchedCount { get; set; }
    public int ExaminedCount { get; set; }
    public int ReadCount { get; set; }
    public string? StopReason { get; set; }
    public ScrapeBreakdown? Breakdown { get; set; }
}
