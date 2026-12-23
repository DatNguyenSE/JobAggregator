using JobAggregator.BusinessLogic.Services.Scraping;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.UnitTests.Scraping;

public class ScrapeContinuationTests
{
    private static ScrapeRun Run(string status, string? stopReason, string? rawDataKey = "raw-jobs/facebook/x.json") => new()
    {
        Id = Guid.NewGuid(), Platform = "facebook", Status = status, StopReason = stopReason,
        RawDataKey = rawDataKey, CreatedAt = DateTime.UtcNow
    };

    [Theory]
    [InlineData(0, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    public void Time_limited_run_is_continued_until_the_maximum(int continueCount, bool expected) =>
        Assert.Equal(expected, ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Partial, "time_limit_reached"), continueCount, 3));

    [Theory]
    [InlineData(ScrapeRunStatus.Partial, "failed")]
    [InlineData(ScrapeRunStatus.Partial, "read_cap_reached")]
    [InlineData(ScrapeRunStatus.Complete, "target_reached")]
    [InlineData(ScrapeRunStatus.Failed, "time_limit_reached")]
    public void Only_partial_runs_stopped_by_the_time_budget_are_continued(string status, string stopReason) =>
        Assert.False(ScrapeContinuation.ShouldContinue(Run(status, stopReason), 0, 3));

    [Fact]
    public void Run_without_raw_data_is_not_continued() =>
        Assert.False(ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Partial, "time_limit_reached", rawDataKey: null), 0, 3));

    [Fact]
    public void Zero_maximum_turns_continuation_off() =>
        Assert.False(ScrapeContinuation.ShouldContinue(Run(ScrapeRunStatus.Partial, "time_limit_reached"), 0, 0));

    [Theory]
    [InlineData(null, ScrapeContinuation.DefaultMaxContinuations)]
    [InlineData("", ScrapeContinuation.DefaultMaxContinuations)]
    [InlineData("abc", ScrapeContinuation.DefaultMaxContinuations)]
    [InlineData("-1", ScrapeContinuation.DefaultMaxContinuations)]
    [InlineData("0", 0)]
    [InlineData("5", 5)]
    [InlineData("99", 10)]
    public void Max_continuations_is_read_from_the_environment_and_bounded(string? value, int expected) =>
        Assert.Equal(expected, ScrapeContinuation.MaxContinuations(name => name == "SCRAPE_MAX_CONTINUATIONS" ? value : null));

    [Fact]
    public void Reopen_puts_the_run_back_to_processing_and_restarts_its_stale_timer()
    {
        var run = Run(ScrapeRunStatus.Partial, "time_limit_reached");
        run.CompletedAt = DateTime.UtcNow.AddMinutes(-1);
        run.StartedAt = DateTime.UtcNow.AddMinutes(-15);
        var now = new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

        ScrapeContinuation.Reopen(run, 2, now);

        Assert.Equal(ScrapeRunStatus.Processing, run.Status);
        Assert.Null(run.CompletedAt);
        Assert.Equal(now, run.StartedAt);
        Assert.Contains("lần 2", run.Message);
    }
}
