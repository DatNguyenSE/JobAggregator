using JobAggregator.DataAccess.Entities;

namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>Pure decision of the final run status and stop reason.</summary>
public static class ScrapeFinish
{
    public sealed record Input(int Target, int Matched, int Failed, int Handled, string? Hint, string? Error);
    public sealed record Decision(string Status, string StopReason);

    public static Decision Decide(Input input)
    {
        if (input.Error != null)
            return new Decision(input.Handled > 0 ? ScrapeRunStatus.Partial : ScrapeRunStatus.Failed, "failed");

        if (input.Target > 0 && input.Matched >= input.Target)
            return new Decision(ScrapeRunStatus.Complete, "target_reached");

        if (input.Hint == "time_limit_reached")
            return new Decision(ScrapeRunStatus.Partial, "time_limit_reached");

        if (input.Failed > 0)
            return new Decision(input.Handled > 0 ? ScrapeRunStatus.Partial : ScrapeRunStatus.Failed, "failed");

        return new Decision(ScrapeRunStatus.Complete,
            input.Hint == "read_cap_reached" ? "read_cap_reached" : "source_exhausted");
    }
}
