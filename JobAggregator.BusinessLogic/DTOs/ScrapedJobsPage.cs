namespace JobAggregator.BusinessLogic.DTOs;

public sealed record ScrapedJobItem(Guid Id, string Title, string Platform, string? GroupName,
    string? EmployerName, string? Location, string? SalaryInfo, string? SourceUrl,
    DateTime FirstSeenAt, DateTime LastSeenAt);

public sealed record ScrapedJobsPage(IReadOnlyList<ScrapedJobItem> Jobs, int Page, bool HasMore);
