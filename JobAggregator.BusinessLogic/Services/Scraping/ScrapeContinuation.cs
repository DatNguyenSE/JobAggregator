using System.Globalization;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>
/// A Facebook run that stops on its time budget (Lambda allows 15 minutes) is continued automatically: the same raw
/// data is queued again and the next invocation examines only the posts without a final receipt, exactly like the
/// manual retry. It does not call Apify again and does not use quota. The number of continuations is bounded.
/// </summary>
public static class ScrapeContinuation
{
    public const int DefaultMaxContinuations = 3;

    /// <summary>SCRAPE_MAX_CONTINUATIONS (0 turns continuation off), default <see cref="DefaultMaxContinuations"/>.</summary>
    public static int MaxContinuations(Func<string, string?> environment) =>
        int.TryParse(environment("SCRAPE_MAX_CONTINUATIONS"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var max) && max >= 0
            ? Math.Min(max, 10)
            : DefaultMaxContinuations;

    /// <summary>True when the finished run stopped only because of the time budget and may be continued once more.</summary>
    public static bool ShouldContinue(ScrapeRun run, int continueCount, int maxContinuations) =>
        run.Status == ScrapeRunStatus.Partial && run.StopReason == SelectionLoop.TimeLimitReached &&
        run.RawDataKey is not null && continueCount < maxContinuations;

    /// <summary>Puts the run back to processing before its continuation is queued (StartedAt restarts the stale timer).</summary>
    public static void Reopen(ScrapeRun run, int continuation, DateTime now)
    {
        run.Status = ScrapeRunStatus.Processing;
        run.CompletedAt = null;
        run.StartedAt = now;
        run.Message = $"Đang xử lý tiếp các bài còn lại (lần {continuation}); không gọi Apify.";
    }
}
