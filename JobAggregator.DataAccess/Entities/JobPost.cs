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
    /// <summary>Experience bucket name (e.g. NoExperience). Null for legacy rows.</summary>
    public string? ExperienceLevel { get; set; }
    /// <summary>Seniority bucket name (e.g. Intern). Independent of ExperienceLevel. Null for legacy rows.</summary>
    public string? SeniorityLevel { get; set; }
    public string? Gender { get; set; }
    public string? AgeRequirement { get; set; }
    public int? Vacancies { get; set; }

    // Employer and work location.
    public string? EmployerName { get; set; }
    /// <summary>HTTPS URL of the employer's logo. Null when the source has none; the UI then draws an initials avatar.</summary>
    public string? EmployerLogoUrl { get; set; }
    public string? ContactPhone { get; set; }
    // How to apply, as stated in the post (Facebook only). Null when the post does not say.
    /// <summary>Lower-case email that receives applications; only an address actually written in the post.</summary>
    public string? ContactEmail { get; set; }
    /// <summary>Required email subject with {{ho_ten}} / {{vi_tri}} placeholders, e.g. "[D&amp;J - {{ho_ten}}]".</summary>
    public string? ApplySubject { get; set; }
    /// <summary>Other application instructions from the post, e.g. "gửi CV PDF kèm ảnh".</summary>
    public string? ApplyNote { get; set; }
    public string? Location { get; set; }
    public virtual ICollection<JobLocation> Locations { get; set; } = new List<JobLocation>();

    // Working arrangements and compensation.
    public string? WorkingFormat { get; set; }
    public string? WorkingHours { get; set; }
    public string? WorkingDays { get; set; }
    public string? SalaryInfo { get; set; }
    public string? HolidayBonuses { get; set; }
    public string? OtherBenefits { get; set; }

    // Classification: up to three occupation labels from the shared catalog, plus the employer's industry.
    public string[] Occupations { get; set; } = Array.Empty<string>();
    public string? Industry { get; set; }

    // Application deadline. Estimated values are PostedDate + CatalogSettings.DefaultExpiryDays
    // and are recalculated when an admin changes that setting.
    public DateTime? ExpiresAt { get; set; }
    public bool ExpiryIsEstimated { get; set; }

    // Source and ingestion timestamps.
    public DateTime PostedDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastScrapedAt { get; set; }
}
