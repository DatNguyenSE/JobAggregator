namespace JobAggregator.BusinessLogic.DTOs;
/// <summary>Scrape statistics of one account over the last <paramref name="Days"/> Vietnam-time days.</summary>
public sealed record RunStatsResponse(int Days, RunStatsTotals Totals, IReadOnlyList<RunStatsDay> Daily,
    IReadOnlyList<RunStatsCount> BySource, IReadOnlyList<RunStatsCount> TopGroups, IReadOnlyList<RunStatsCount> TopKeywords,
    IReadOnlyList<RunStatsCount> StopReasons);
/// <summary>
/// <paramref name="MatchedJobs"/> counts jobs that fit the run's criteria (new + updated + unchanged).
/// <paramref name="RequestedJobs"/> and <paramref name="FilledJobs"/> are over finished runs only: FilledJobs is
/// matched jobs capped at each run's request, so FilledJobs / RequestedJobs is how full the runs came back.
/// </summary>
public sealed record RunStatsTotals(int Runs, int NewJobs, int UpdatedJobs, int MatchedJobs, int RequestedJobs,
    int FilledJobs, int RunsReachedTarget, int FailedRuns, int RunningRuns);
/// <summary>One Vietnam-time day (yyyy-MM-dd). Every day of the range is present, with zeros when idle.</summary>
public sealed record RunStatsDay(string Date, int Runs, int NewJobs, int UpdatedJobs, int MatchedJobs);
/// <summary>A named bucket: a source, a Facebook group, a keyword or a stop reason.</summary>
public sealed record RunStatsCount(string Name, int Runs, int NewJobs);