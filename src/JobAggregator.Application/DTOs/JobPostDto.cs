using System;
using JobAggregator.Application.ApplyByEmail;
using JobAggregator.Application.Catalog;

namespace JobAggregator.Application.DTOs
{
    public class JobPostDto
    {
        public Guid Id { get; set; }
        public Guid? FacebookGroupId { get; set; }
        public string[] Roles { get; set; } = Array.Empty<string>();
        public string Title { get; set; } = string.Empty;
        public string? SalaryInfo { get; set; } 
        public string? Requirements { get; set; }
        public string? Location { get; set; }
        public string? EmployerName { get; set; }
        public string? EmployerLogoUrl { get; set; }
        public string? ContactPhone { get; set; }
        // How to apply, as stated in the post (Facebook only). See ApplyContact for the rules.
        public string? ContactEmail { get; set; }
        public string? ApplySubject { get; set; }
        public string? ApplyNote { get; set; }
        public string? SpecificAddress { get; set; }

        public List<JobLocationDto> Locations { get; set; } = new List<JobLocationDto>();

        // Thông tin thời gian làm việc
        public string? WorkingHours { get; set; }  
        public string? WorkingDays { get; set; }  
        public string? HolidayBonuses { get; set; } 
        public string OtherBenefits { get; set; } = string.Empty;
        public string SourceUrl { get; set; } = string.Empty; 
        public string Platform { get; set; } = string.Empty; 
        public string ExternalId { get; set; } = string.Empty; 
        
        public string JobInfo { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public int? Vacancies { get; set; }
        public string WorkingFormat { get; set; } = string.Empty;
        public string AgeRequirement { get; set; } = string.Empty;
        public string Experience { get; set; } = string.Empty;
        // Normalized buckets; null when absent (older raw JSON has no such fields).
        public string? ExperienceLevel { get; set; }
        public string? SeniorityLevel { get; set; }

        // Up to three labels from OccupationCatalog, and the employer's industry (Vieclam24h only).
        public string[] Occupations { get; set; } = Array.Empty<string>();
        public string? Industry { get; set; }

        // Application deadline in UTC. Null means the source did not state one; ingestion then estimates it.
        public DateTime? ExpiresAt { get; set; }
        public bool ExpiryIsEstimated { get; set; }

        // Facebook only: a deadline as written in the post. Read from the model output, never sent to clients.
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? ApplicationDeadline { get; set; }

        public string PostedDate { get; set; } = string.Empty;

        /// <summary>The caller's own mark: "applied", "rejected" or null (unmarked). Never stored on the job.</summary>
        public string? UserStatus { get; set; }
    }
}
