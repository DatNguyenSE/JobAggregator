using System.Text.Json;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

public sealed record FacebookScrapeInput
{
    public string? FacebookGroupUrl { get; init; }
    public string? FacebookSearchKeyword { get; init; }
    public string? FacebookViewOption { get; init; }
    public string? FacebookOnlyPostsNewerThan { get; init; }
    public string[] ExcludedExternalIds { get; init; } = [];
    public int MaxJobs { get; init; } = 5;

    internal static FacebookScrapeInput From(SearchCriteriaDto criteria) => new()
    {
        FacebookGroupUrl = criteria.FacebookGroupUrl,
        FacebookSearchKeyword = string.IsNullOrWhiteSpace(criteria.FacebookSearchKeyword)
            ? null : criteria.FacebookSearchKeyword.Trim(),
        FacebookViewOption = criteria.FacebookViewOption,
        FacebookOnlyPostsNewerThan = criteria.FacebookOnlyPostsNewerThan,
        ExcludedExternalIds = criteria.ExcludedExternalIds,
        MaxJobs = criteria.MaxJobs
    };

    internal static FacebookScrapeInput Read(ScrapeRun run) =>
        JsonSerializer.Deserialize<FacebookScrapeInput>(run.CriteriaJson) ?? throw new JsonException("Missing Facebook input.");
}

public sealed record Vieclam24hScrapeInput
{
    public string Keyword { get; init; } = "";
    public string Location { get; init; } = "";
    public string JobType { get; init; } = "";
    public string[] ExcludedExternalIds { get; init; } = [];
    public int MaxJobs { get; init; } = 5;

    internal static Vieclam24hScrapeInput From(SearchCriteriaDto criteria) => new()
    {
        Keyword = criteria.Keyword,
        Location = criteria.Location,
        JobType = criteria.JobType,
        ExcludedExternalIds = criteria.ExcludedExternalIds,
        MaxJobs = criteria.MaxJobs
    };

    internal static Vieclam24hScrapeInput Read(ScrapeRun run) =>
        JsonSerializer.Deserialize<Vieclam24hScrapeInput>(run.CriteriaJson) ?? throw new JsonException("Missing Vieclam24h input.");
}
