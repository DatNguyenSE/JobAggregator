namespace JobAggregator.BusinessLogic.Services.Scraping;

public sealed record ScrapeBreakdown(
    int New,
    int Updated,
    int Unchanged,
    int NotRecruitment,
    int OutsideKeyword,
    int OutsideWindow,
    int TooOld,
    int OutsideExperience,
    int Expired,
    int Failed,
    int NotNeeded);

public sealed record ScrapeProgress(
    int TargetCount,
    int MatchedCount,
    int ExaminedCount,
    int ReadCount,
    ScrapeBreakdown Breakdown);

public static class ScrapeOutcomeSummary
{
    public static ScrapeProgress From(IReadOnlyDictionary<string, string> receipts, int target, int readCount)
    {
        int n = 0, u = 0, un = 0, nr = 0, ok = 0, ow = 0, to = 0, oe = 0, ex = 0, f = 0, nn = 0;
        foreach (var value in receipts.Values)
        {
            switch (value)
            {
                case ScrapeOutcomes.Inserted: n++; break;
                case ScrapeOutcomes.Updated: u++; break;
                case ScrapeOutcomes.Unchanged: un++; break;
                case ScrapeOutcomes.Rejected: nr++; break;
                case ScrapeOutcomes.OutsideSearch: ok++; break;
                case ScrapeOutcomes.OutsideWindow: ow++; break;
                case ScrapeOutcomes.TooOld: to++; break;
                case ScrapeOutcomes.OutsideExperience: oe++; break;
                case ScrapeOutcomes.Expired: ex++; break;
                case ScrapeOutcomes.NotNeeded: nn++; break;
                default: f++; break; // "failed", "failed:*" and unrecognized values
            }
        }

        var breakdown = new ScrapeBreakdown(n, u, un, nr, ok, ow, to, oe, ex, f, nn);
        return new ScrapeProgress(target, n + u + un, receipts.Count - nn, readCount, breakdown);
    }
}
