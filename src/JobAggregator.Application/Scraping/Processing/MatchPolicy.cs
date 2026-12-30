using JobAggregator.Application.Catalog.Matching;
namespace JobAggregator.Application.Scraping.Processing;

public enum MatchResult { Matching, OutsideWindow, TooOld, Expired, OutsideSearch, OutsideExperience }

public sealed record JobDecision(bool SaveToCatalog, bool LinkToUser, bool CountsTowardTarget, string? Outcome);

/// <summary>Pure matching and persistence decisions for extracted jobs. No I/O.</summary>
public static class MatchPolicy
{
    public static MatchResult Evaluate(
        DateTime now,
        DateTime? freshnessCutoff,
        DateTime? maxAgeCutoff,
        DateTime postedUtc,
        DateTime? expiresAtUtc,
        bool keywordMatches,
        string? experienceLevel,
        IReadOnlyCollection<string> experienceFilter,
        string? seniorityLevel,
        IReadOnlyCollection<string> seniorityFilter)
    {
        if (freshnessCutoff is not null && postedUtc < freshnessCutoff) return MatchResult.OutsideWindow;
        if (maxAgeCutoff is not null && postedUtc < maxAgeCutoff) return MatchResult.TooOld;
        if (expiresAtUtc is not null && expiresAtUtc < now) return MatchResult.Expired;
        if (!keywordMatches) return MatchResult.OutsideSearch;
        if (!ExperienceLevels.Matches(experienceLevel, experienceFilter)
            || !SeniorityLevels.Matches(seniorityLevel, seniorityFilter))
            return MatchResult.OutsideExperience;
        return MatchResult.Matching;
    }

    public static string? ToOutcome(MatchResult result) => result switch
    {
        MatchResult.Matching => null,
        MatchResult.OutsideWindow => ScrapeOutcomes.OutsideWindow,
        MatchResult.TooOld => ScrapeOutcomes.TooOld,
        MatchResult.Expired => ScrapeOutcomes.Expired,
        MatchResult.OutsideSearch => ScrapeOutcomes.OutsideSearch,
        MatchResult.OutsideExperience => ScrapeOutcomes.OutsideExperience,
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, null)
    };

    public static JobDecision Decide(ExtractionAttempt attempt, MatchResult result, bool existedBefore)
    {
        if (!attempt.HasJob) return new JobDecision(false, false, false, null);

        return result switch
        {
            MatchResult.OutsideWindow or MatchResult.TooOld =>
                new JobDecision(false, false, false, ToOutcome(result)),
            MatchResult.Matching =>
                new JobDecision(true, true, true, existedBefore ? ScrapeOutcomes.Updated : ScrapeOutcomes.Inserted),
            _ => new JobDecision(true, false, false, ToOutcome(result))
        };
    }
}
