namespace JobAggregator.BusinessLogic.Services.Scraping;

public sealed record SelectionOptions(int Target, TimeSpan Budget);

/// <summary>StopHint: target_reached | exhausted | time_limit_reached.</summary>
public sealed record SelectionResult(string StopHint, int Judged);

/// <summary>Pure sequential selection: judges posts in order until Target matches or the time budget ends.</summary>
public static class SelectionLoop
{
    public const string TargetReached = "target_reached";
    public const string Exhausted = "exhausted";
    public const string TimeLimitReached = "time_limit_reached";

    public static async Task<SelectionResult> RunAsync(
        IReadOnlyList<string> postIds,
        IDictionary<string, string> receipts,
        SelectionOptions options,
        Func<string, Task<string>> judge,
        Func<string, Task> recordProgress,
        Func<TimeSpan> elapsed)
    {
        var matched = receipts.Values.Count(ScrapeOutcomes.IsMatching);
        var judged = 0;
        var timedOut = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var id in postIds)
        {
            if (!seen.Add(id)) continue;

            if (receipts.TryGetValue(id, out var existing) && ScrapeOutcomes.IsTerminal(existing))
                continue;

            if (matched >= options.Target)
            {
                receipts[id] = ScrapeOutcomes.NotNeeded;
                await recordProgress(id);
                continue;
            }

            if (elapsed() >= options.Budget)
            {
                timedOut = true;
                break;
            }

            var outcome = await judge(id);
            judged++;
            receipts[id] = outcome;
            await recordProgress(id);
            if (ScrapeOutcomes.IsMatching(outcome)) matched++;
        }

        var hint = timedOut ? TimeLimitReached
            : matched >= options.Target ? TargetReached
            : Exhausted;
        return new SelectionResult(hint, judged);
    }
}
