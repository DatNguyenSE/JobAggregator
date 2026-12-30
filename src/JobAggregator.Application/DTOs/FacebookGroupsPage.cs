namespace JobAggregator.Application.DTOs;

/// <summary>A known Facebook group, with how many stored jobs came from it and what its last complete run read.</summary>
public sealed record FacebookGroupItem(Guid Id, string Name, string CanonicalUrl, string? Province,
    DateTime? LastSuccessfulScrapedAt, int JobCount, int? LastFetchedCount);

/// <summary>One page of groups, plus every province that has a group (the values of the province filter).</summary>
public sealed record FacebookGroupsPage(IReadOnlyList<FacebookGroupItem> Groups, int Page, bool HasMore,
    IReadOnlyList<string> Provinces);
