using System;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Catalog.Matching;

namespace JobAggregator.Application.DTOs
{
    public class SearchCriteriaDto
    {
        public Guid? FacebookGroupId { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public string? FacebookGroupUrl { get; set; }
        public string? FacebookSearchKeyword { get; set; }
        public string? FacebookViewOption { get; set; }
        public string? FacebookOnlyPostsNewerThan { get; set; }
        public int? FacebookFreshnessDays { get; set; }
        public string[] ExperienceLevels { get; set; } = Array.Empty<string>();
        public string[] SeniorityLevels { get; set; } = Array.Empty<string>();
        public string Keyword { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string JobType { get; set; } = string.Empty;
        public string[] Sources { get; set; } = Array.Empty<string>();
        public string Province { get; set; } = "";
        public string District { get; set; } = "";
        public Guid? RequestId { get; set; }
        public string[] ExcludedExternalIds { get; set; } = Array.Empty<string>();
        public int MaxJobs { get; set; } = 5;
        // Stored-job search only: an occupation label from OccupationCatalog, and whether to also return expired jobs.
        public string? Occupation { get; set; }
        public bool IncludeExpired { get; set; }
        // Profile filter ("Lọc theo hồ sơ"): every field is optional and applied on its own. Empty means not applied.
        /// <summary>Any-of occupation labels (OccupationCatalog)</summary>
        public string[] Occupations { get; set; } = Array.Empty<string>();
        /// <summary>Any-of skills, matched as phrases in the title, roles, requirements and description</summary>
        public string[] Skills { get; set; } = Array.Empty<string>();
        /// <summary>Wanted shifts: morning, afternoon, evening, weekend, flexible</summary>
        public string[] Shifts { get; set; } = Array.Empty<string>();
        public long? SalaryMinVnd { get; set; }
        public long? SalaryMaxVnd { get; set; }
        /// <summary>month or hour; the salary is only compared with jobs quoted per the same period</summary>
        public string? SalaryPeriod { get; set; }
        /// <summary>Stored-job search only: the caller's marks to keep (none, applied, rejected). Empty means every job.</summary>
        public string[] UserStatuses { get; set; } = Array.Empty<string>();
    }
}
