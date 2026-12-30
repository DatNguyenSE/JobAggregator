using JobAggregator.Application.Catalog.Matching;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

/// <summary>Browsing filters for experience and seniority. Pure logic, no database: run with --levels.</summary>
static class LevelFilterChecks
{
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }

    static JobPost Job(string platform, string? experienceLevel = null, string? seniorityLevel = null, string? experienceText = null) =>
        new() { Platform = platform, ExperienceLevel = experienceLevel, SeniorityLevel = seniorityLevel, Experience = experienceText };

    static bool Experience(JobPost job, params string[] levels) => ExperienceLevels.Predicate(levels).Compile()(job);
    static bool Seniority(JobPost job, params string[] levels) => SeniorityLevels.Predicate(levels).Compile()(job);

    public static Task RunAsync()
    {
        // Experience: a known level must be in the chosen set.
        Check(Experience(Job("facebook", "OneToTwoYears"), "OneToTwoYears"), "Known level inside the filter passes");
        Check(!Experience(Job("facebook", "UnderOneYear"), "OneToTwoYears"), "Known level outside the filter is hidden");
        Check(Experience(Job("facebook", "OneToTwoYears"), "UnderOneYear", "OneToTwoYears", "ThreeToFiveYears"), "A range of levels matches any level in it");

        // Unknown level: hidden when browsing, even though scraping keeps it.
        Check(!Experience(Job("facebook"), "OverFiveYears"), "Facebook job with no level is hidden");
        Check(!Experience(Job("vieclam24h"), "OverFiveYears"), "Vieclam24h job with no level and no text is hidden");
        Check(ExperienceLevels.Matches(null, ["OverFiveYears"]), "Scraping still keeps an unknown level");

        // Older Vieclam24h rows have the text but no level.
        Check(Experience(Job("vieclam24h", experienceText: "Chưa có kinh nghiệm"), "NoExperience"), "Old row 'Chưa có kinh nghiệm' counts as NoExperience");
        Check(Experience(Job("vieclam24h", experienceText: "1 năm"), "OneToTwoYears"), "Old row '1 năm' counts as OneToTwoYears");
        Check(Experience(Job("vieclam24h", experienceText: "2 năm"), "OneToTwoYears"), "Old row '2 năm' counts as OneToTwoYears");
        Check(Experience(Job("vieclam24h", experienceText: "5 năm"), "ThreeToFiveYears"), "Old row '5 năm' counts as ThreeToFiveYears");
        Check(Experience(Job("vieclam24h", experienceText: "Dưới 1 năm"), "UnderOneYear"), "Old row 'Dưới 1 năm' counts as UnderOneYear");
        Check(!Experience(Job("vieclam24h", experienceText: "1 năm"), "NoExperience"), "Old row text does not leak into another level");
        Check(!Experience(Job("facebook", experienceText: "1 năm"), "OneToTwoYears"), "Free text on a Facebook job is not trusted");
        Check(!Experience(Job("vieclam24h", experienceText: "Không yêu cầu"), "NoExperience"), "Unmapped text stays unknown");
        Check(!Experience(Job("vieclam24h", "UnderOneYear", experienceText: "1 năm"), "OneToTwoYears"), "A stored level wins over the text");

        // Seniority.
        Check(Seniority(Job("facebook", seniorityLevel: "Senior"), "Senior"), "Seniority inside the filter passes");
        Check(!Seniority(Job("facebook", seniorityLevel: "Junior"), "Senior"), "Seniority outside the filter is hidden");
        Check(!Seniority(Job("vieclam24h"), "Senior"), "Job with no seniority is hidden");
        Check(Seniority(Job("vieclam24h", seniorityLevel: "Intern"), "Intern", "Fresher"), "Seniority range matches any level in it");

        // The same predicates must translate to PostgreSQL. ToQueryString builds the SQL without connecting.
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Username=none").Options;
        using var db = new AppDbContext(options);
        var experienceSql = db.JobPosts.Where(ExperienceLevels.Predicate(["NoExperience", "OneToTwoYears"])).ToQueryString();
        Check(experienceSql.Contains("ExperienceLevel") && !experienceSql.Contains("IS NULL OR"), "Experience filter translates to SQL without a pass-through for unknown levels");
        var senioritySql = db.JobPosts.Where(SeniorityLevels.Predicate(["Senior"])).ToQueryString();
        Check(senioritySql.Contains("SeniorityLevel"), "Seniority filter translates to SQL");

        // An empty filter means no filter.
        Check(Experience(Job("facebook")) && Seniority(Job("facebook")), "Empty filter keeps everything");
        Console.WriteLine($"{checks} level filter checks passed.");
        return Task.CompletedTask;
    }
}
