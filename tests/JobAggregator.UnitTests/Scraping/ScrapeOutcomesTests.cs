using JobAggregator.BusinessLogic.Services.Scraping;

namespace JobAggregator.UnitTests.Scraping;

public class ScrapeOutcomesTests
{
    [Theory]
    [InlineData(ScrapeOutcomes.Inserted, true, true)]
    [InlineData(ScrapeOutcomes.Updated, true, true)]
    [InlineData(ScrapeOutcomes.Unchanged, true, true)]
    [InlineData(ScrapeOutcomes.Rejected, false, true)]
    [InlineData(ScrapeOutcomes.OutsideSearch, false, true)]
    [InlineData(ScrapeOutcomes.OutsideWindow, false, true)]
    [InlineData(ScrapeOutcomes.TooOld, false, true)]
    [InlineData(ScrapeOutcomes.OutsideExperience, false, true)]
    [InlineData(ScrapeOutcomes.Expired, false, true)]
    [InlineData(ScrapeOutcomes.NotNeeded, false, true)]
    // Failures are not final: retry and continuation examine the post again.
    [InlineData("failed", false, false)]
    [InlineData("failed:invalid_json", false, false)]
    [InlineData(null, false, false)]
    [InlineData("", false, false)]
    public void Matching_and_terminal_outcomes(string? outcome, bool matching, bool terminal)
    {
        Assert.Equal(matching, ScrapeOutcomes.IsMatching(outcome));
        Assert.Equal(terminal, ScrapeOutcomes.IsTerminal(outcome));
    }
}
