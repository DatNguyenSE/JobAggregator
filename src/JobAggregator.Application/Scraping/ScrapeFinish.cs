using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Scraping;

/// <summary>Pure decision of the final run status and stop reason.</summary>
public static class ScrapeFinish
{
    public sealed record Input(int Target, int Matched, int Failed, int Handled, string? Hint, string? Error);
    public sealed record Decision(string Status, string StopReason);

    public static Decision Decide(Input input)
    {
        if (input.Error != null)
            return new Decision(PartialOrFailed(input), StopReasons.Failed);
        if (input.Target > 0 && input.Matched >= input.Target)
            return new Decision(ScrapeRunStatus.Complete, StopReasons.TargetReached);
        if (input.Hint == StopReasons.TimeLimitReached)
            return new Decision(ScrapeRunStatus.Partial, StopReasons.TimeLimitReached);
        if (input.Failed > 0)
            return new Decision(PartialOrFailed(input), StopReasons.Failed);
        return new Decision(ScrapeRunStatus.Complete,
            input.Hint == StopReasons.ReadCapReached ? StopReasons.ReadCapReached : StopReasons.SourceExhausted);
    }

    /// <summary>A run that handled at least one item keeps its results as partial; otherwise it failed.</summary>
    private static string PartialOrFailed(Input input) =>
        input.Handled > 0 ? ScrapeRunStatus.Partial : ScrapeRunStatus.Failed;
}
