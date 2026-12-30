using JobAggregator.Application.Scraping;
using JobAggregator.Application.Scraping.Processing;

namespace JobAggregator.UnitTests.Scraping;

public class SelectionLoopTests
{
    private static readonly SelectionOptions TwoMatches = new(Target: 2, Budget: TimeSpan.FromMinutes(13));

    private static Task<SelectionResult> Run(IReadOnlyList<string> posts, IDictionary<string, string> receipts,
        SelectionOptions options, Func<string, string> judge, List<string>? judged = null, Func<TimeSpan>? elapsed = null) =>
        SelectionLoop.RunAsync(posts, receipts, options,
            id => { judged?.Add(id); return Task.FromResult(judge(id)); },
            _ => Task.CompletedTask,
            elapsed ?? (() => TimeSpan.Zero));

    [Fact]
    public async Task Stops_judging_at_the_target_and_marks_the_rest_not_needed()
    {
        var receipts = new Dictionary<string, string>();
        var judged = new List<string>();

        var result = await Run(["a", "b", "c", "d"], receipts, TwoMatches, _ => ScrapeOutcomes.Inserted, judged);

        Assert.Equal(SelectionLoop.TargetReached, result.StopHint);
        Assert.Equal(2, result.Judged);
        Assert.Equal(new[] { "a", "b" }, judged);
        Assert.Equal(ScrapeOutcomes.NotNeeded, receipts["c"]);
        Assert.Equal(ScrapeOutcomes.NotNeeded, receipts["d"]);
    }

    [Fact]
    public async Task Posts_with_a_final_receipt_are_skipped_and_still_count()
    {
        var receipts = new Dictionary<string, string> { ["a"] = ScrapeOutcomes.Updated };
        var judged = new List<string>();

        var result = await Run(["a", "b", "c"], receipts, TwoMatches, _ => ScrapeOutcomes.Inserted, judged);

        Assert.Equal(new[] { "b" }, judged);
        Assert.Equal(SelectionLoop.TargetReached, result.StopHint);
    }

    [Fact]
    public async Task Failed_posts_are_judged_again()
    {
        var receipts = new Dictionary<string, string> { ["a"] = "failed:invalid_json" };
        var judged = new List<string>();

        await Run(["a"], receipts, TwoMatches, _ => ScrapeOutcomes.Inserted, judged);

        Assert.Equal(new[] { "a" }, judged);
        Assert.Equal(ScrapeOutcomes.Inserted, receipts["a"]);
    }

    [Fact]
    public async Task Rejected_posts_do_not_count_towards_the_target()
    {
        var receipts = new Dictionary<string, string>();

        var result = await Run(["a", "b", "c"], receipts, TwoMatches,
            id => id == "b" ? ScrapeOutcomes.Inserted : ScrapeOutcomes.OutsideSearch);

        Assert.Equal(SelectionLoop.Exhausted, result.StopHint);
        Assert.Equal(3, result.Judged);
    }

    [Fact]
    public async Task Stops_on_the_time_budget_and_leaves_unjudged_posts_without_a_receipt()
    {
        var receipts = new Dictionary<string, string>();
        var calls = 0;
        // The budget is spent after the first post.
        TimeSpan Elapsed() => calls == 0 ? TimeSpan.Zero : TimeSpan.FromMinutes(14);

        var result = await Run(["a", "b", "c"], receipts, TwoMatches,
            _ => { calls++; return ScrapeOutcomes.Inserted; }, elapsed: Elapsed);

        Assert.Equal(SelectionLoop.TimeLimitReached, result.StopHint);
        Assert.Equal(1, result.Judged);
        Assert.False(receipts.ContainsKey("b"));
        Assert.False(receipts.ContainsKey("c"));
    }

    [Fact]
    public async Task Duplicate_post_ids_are_judged_once()
    {
        var judged = new List<string>();

        await Run(["a", "a", "b"], new Dictionary<string, string>(), new SelectionOptions(5, TimeSpan.FromMinutes(13)),
            _ => ScrapeOutcomes.Inserted, judged);

        Assert.Equal(new[] { "a", "b" }, judged);
    }
}
