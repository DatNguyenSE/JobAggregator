namespace JobAggregator.Domain.Entities;

public class PlanPolicy
{
    public string Code { get; set; } = PlanCodes.Free;
    public int FacebookGroupLimit { get; set; }
    public int PostsPerRun { get; set; }
    /// <summary>Whether accounts on this plan may start new runs. An administrator can switch it off to pause scraping (ADMIN-03).</summary>
    public bool ScrapingEnabled { get; set; }
    /// <summary>Most jobs one account may ask Facebook runs for in a Vietnam day, summed over its runs (QUOTA-07).</summary>
    public int FacebookJobsPerDay { get; set; }
    /// <summary>Most jobs one account may ask Vieclam24h runs for in a Vietnam day, summed over its runs (QUOTA-07).</summary>
    public int Vieclam24hJobsPerDay { get; set; }
    public int Version { get; set; } = 1;

    /// <summary>The daily job limit of one source.</summary>
    public int JobsPerDay(string platform) => platform == Platforms.Facebook ? FacebookJobsPerDay : Vieclam24hJobsPerDay;
}
