namespace JobAggregator.BusinessLogic.Services.Scraping;

public static class ReadCap
{
    public const int Ceiling = 500;
    public const int DefaultMultiplier = 3;
    public const int MinMultiplier = 1;
    public const int MaxMultiplier = 5;
    public const string MultiplierVariable = "SCRAPE_READ_MULTIPLIER";

    /// <summary>min(target × multiplier, 500), never below min(target, 500).</summary>
    public static int For(int target, int multiplier)
    {
        var floor = (int)Math.Min(target, (long)Ceiling);
        var capped = (int)Math.Min((long)target * multiplier, Ceiling);
        return Math.Max(capped, floor);
    }

    public static int MultiplierFromEnvironment()
    {
        var raw = Environment.GetEnvironmentVariable(MultiplierVariable);
        if (!int.TryParse(raw?.Trim(), out var value)) return DefaultMultiplier;
        return Math.Clamp(value, MinMultiplier, MaxMultiplier);
    }
}
