using JobAggregator.Application.DTOs;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Catalog.Search;

/// <summary>Which platform a request names in <see cref="SearchCriteriaDto.Sources"/>.</summary>
internal static class CriteriaSources
{
    /// <summary>A scrape reads exactly one platform.</summary>
    public static string ForScrape(SearchCriteriaDto criteria)
    {
        var sources = Normalize(criteria);
        if (sources.Length != 1 || !Platforms.IsKnown(sources[0]))
            throw new ScrapeValidationException("Chọn đúng một nguồn Facebook hoặc Vieclam24h.");
        return sources[0];
    }

    /// <summary>A stored-job search accepts one platform, or both (or none) meaning <see cref="Platforms.All"/>.</summary>
    public static string ForSearch(SearchCriteriaDto criteria)
    {
        var sources = Normalize(criteria);
        if (!sources.All(Platforms.IsKnown))
            throw new ScrapeValidationException("Nguồn việc làm không hợp lệ.");
        return sources.Length == 1 ? sources[0] : Platforms.All;
    }

    private static string[] Normalize(SearchCriteriaDto criteria) =>
        (criteria.Sources ?? []).Select(source => source.Trim().ToLowerInvariant()).Distinct().ToArray();
}
