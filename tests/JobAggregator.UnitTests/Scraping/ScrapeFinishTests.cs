using JobAggregator.BusinessLogic.Services.Scraping;
using JobAggregator.DataAccess.Entities;

namespace JobAggregator.UnitTests.Scraping;

public class ScrapeFinishTests
{
    [Theory]
    // An error wins over everything else; work already done keeps the run partial.
    [InlineData(5, 5, 0, 5, null, "boom", ScrapeRunStatus.Partial, "failed")]
    [InlineData(5, 0, 0, 0, null, "boom", ScrapeRunStatus.Failed, "failed")]
    // Reaching the target completes the run, even if the time budget also ran out.
    [InlineData(5, 5, 0, 5, null, null, ScrapeRunStatus.Complete, "target_reached")]
    [InlineData(5, 6, 0, 6, null, null, ScrapeRunStatus.Complete, "target_reached")]
    [InlineData(5, 5, 0, 5, "time_limit_reached", null, ScrapeRunStatus.Complete, "target_reached")]
    // Out of time before the target: partial, so it can be continued or retried.
    [InlineData(5, 2, 0, 2, "time_limit_reached", null, ScrapeRunStatus.Partial, "time_limit_reached")]
    // Some posts failed.
    [InlineData(5, 2, 1, 3, null, null, ScrapeRunStatus.Partial, "failed")]
    [InlineData(5, 0, 2, 0, null, null, ScrapeRunStatus.Failed, "failed")]
    // Nothing more to read.
    [InlineData(5, 2, 0, 2, "read_cap_reached", null, ScrapeRunStatus.Complete, "read_cap_reached")]
    [InlineData(5, 2, 0, 2, "exhausted", null, ScrapeRunStatus.Complete, "source_exhausted")]
    [InlineData(5, 2, 0, 2, null, null, ScrapeRunStatus.Complete, "source_exhausted")]
    // A run without a target never counts as "target reached".
    [InlineData(0, 0, 0, 0, null, null, ScrapeRunStatus.Complete, "source_exhausted")]
    public void Decide_maps_counters_to_status_and_stop_reason(int target, int matched, int failed, int handled,
        string? hint, string? error, string status, string stopReason)
    {
        var decision = ScrapeFinish.Decide(new ScrapeFinish.Input(target, matched, failed, handled, hint, error));

        Assert.Equal(status, decision.Status);
        Assert.Equal(stopReason, decision.StopReason);
    }
}
