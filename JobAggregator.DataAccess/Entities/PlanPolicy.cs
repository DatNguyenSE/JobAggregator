namespace JobAggregator.DataAccess.Entities;

public class PlanPolicy
{
    public string Code { get; set; } = "Free";
    public int FacebookGroupLimit { get; set; }
    public int PostsPerRun { get; set; }
    // Fail closed until quota reservations and ownership enforcement are deployed and tested.
    public bool ScrapingEnabled { get; set; }
    public int Version { get; set; } = 1;
}
