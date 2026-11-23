namespace JobAggregator.DataAccess.Entities;

public class JobPost
{
    // Source identity and provenance.
    public Guid Id { get; set; }
    public string Platform { get; set; } = null!;
    public string ExternalId { get; set; } = null!;
    public string SourceUrl { get; set; } = null!;
    public Guid? FacebookGroupId { get; set; }
    public FacebookGroup? FacebookGroup { get; set; }
    public Guid SearchKeywordId { get; set; }
    public SearchKeyword SearchKeyword { get; set; } = null!;
    public string? ContentHash { get; set; }

    // Posting and candidate requirements.
    public string Title { get; set; } = null!;
    public string? JobInfo { get; set; }
    public string[] Roles { get; set; } = Array.Empty<string>();
    public string? Requirements { get; set; }
    public string? Experience { get; set; }
    public string? Gender { get; set; }
    public string? AgeRequirement { get; set; }
    public int? Vacancies { get; set; }

    // Employer and work location.
    public string? EmployerName { get; set; }
    public string? ContactPhone { get; set; }
    public string? Location { get; set; }
    public virtual ICollection<JobLocation> Locations { get; set; } = new List<JobLocation>();

    // Working arrangements and compensation.
    public string? WorkingFormat { get; set; }
    public string? WorkingHours { get; set; }
    public string? WorkingDays { get; set; }
    public string? SalaryInfo { get; set; }
    public string? HolidayBonuses { get; set; }
    public string? OtherBenefits { get; set; }

    // Source and ingestion timestamps.
    public DateTime PostedDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastScrapedAt { get; set; }
}
