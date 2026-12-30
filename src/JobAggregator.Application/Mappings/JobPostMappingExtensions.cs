using JobAggregator.Domain.Entities;
using JobAggregator.Application.DTOs;
using JobAggregator.Application.ApplyByEmail;
using JobAggregator.Application.Catalog;
using System;
using System.Linq;

namespace JobAggregator.Application.Mappings
{
    public static class JobPostMappingExtensions
    {
        public static JobPostDto ToDto(this JobPost entity)
        {
            if (entity == null) return null!;

            return new JobPostDto
            {
                Id = entity.Id,
                FacebookGroupId = entity.FacebookGroupId,
                Roles = entity.Roles,
                Title = entity.Title,
                SalaryInfo = entity.SalaryInfo,
                Requirements = entity.Requirements,
                Location = entity.Location,
                EmployerName = entity.EmployerName,
                EmployerLogoUrl = entity.EmployerLogoUrl,
                ContactPhone = entity.ContactPhone,
                ContactEmail = entity.ContactEmail,
                ApplySubject = entity.ApplySubject,
                ApplyNote = entity.ApplyNote,
                Locations = entity.Locations?.Select(l => new JobLocationDto 
                {
                    Province = l.Province,
                    District = l.District,
                    ExactAddress = l.ExactAddress
                }).ToList() ?? new List<JobLocationDto>(),
                WorkingHours = entity.WorkingHours,
                WorkingDays = entity.WorkingDays,
                HolidayBonuses = entity.HolidayBonuses,
                OtherBenefits = entity.OtherBenefits ?? "",
                SourceUrl = entity.SourceUrl,
                Platform = entity.Platform,
                ExternalId = entity.ExternalId,
                PostedDate = entity.PostedDate.ToString("yyyy-MM-dd"),
                JobInfo = entity.JobInfo ?? "",
                Gender = entity.Gender ?? "",
                Vacancies = entity.Vacancies,
                WorkingFormat = entity.WorkingFormat ?? "",
                AgeRequirement = entity.AgeRequirement ?? "",
                Experience = entity.Experience ?? "",
                ExperienceLevel = entity.ExperienceLevel,
                SeniorityLevel = entity.SeniorityLevel,
                Occupations = entity.Occupations ?? Array.Empty<string>(),
                Industry = entity.Industry,
                ExpiresAt = entity.ExpiresAt,
                ExpiryIsEstimated = entity.ExpiryIsEstimated
            };
        }

        /// <summary>
        /// Builds the entity (and its locations) to save for a scraped job. Nothing is written here. A job without a
        /// structured location keeps its single address as one location.
        /// </summary>
        public static JobPost ToEntity(this JobPostDto dto, Guid searchKeywordId)
        {
            if (dto == null) return null!;

            DateTime parsedDate = DateTime.UtcNow;
            if (DateTime.TryParse(dto.PostedDate, out var tempDate))
            {
                parsedDate = DateTime.SpecifyKind(tempDate, DateTimeKind.Utc);
            }

            return new JobPost
            {
                Id = dto.Id != Guid.Empty ? dto.Id : Guid.NewGuid(),
                SearchKeywordId = searchKeywordId,
                FacebookGroupId = dto.FacebookGroupId,
                Roles = dto.Roles ?? Array.Empty<string>(),
                Title = string.IsNullOrWhiteSpace(dto.Title) ? "Không có tiêu đề" : dto.Title,
                SalaryInfo = dto.SalaryInfo,
                Requirements = dto.Requirements,
                Location = dto.Location,
                EmployerName = dto.EmployerName,
                EmployerLogoUrl = EmployerLogo.Sanitize(dto.EmployerLogoUrl),
                ContactPhone = dto.ContactPhone,
                // Stored values are re-checked here too, so no path can write an invalid address or an oversized text.
                ContactEmail = ApplyContact.NormalizeEmail(dto.ContactEmail),
                ApplySubject = ApplyContact.NormalizeSubject(dto.ApplySubject),
                ApplyNote = ApplyContact.NormalizeNote(dto.ApplyNote),
                Locations = (dto.Locations?.Count > 0 ? dto.Locations :
                    string.IsNullOrWhiteSpace(dto.SpecificAddress) ? new List<JobLocationDto>() :
                    new List<JobLocationDto> { new() { ExactAddress = dto.SpecificAddress } }).Select(l => new JobLocation 
                {
                    Province = l.Province,
                    District = l.District,
                    ExactAddress = l.ExactAddress
                }).ToList() ?? new List<JobLocation>(),
                WorkingHours = dto.WorkingHours,
                WorkingDays = dto.WorkingDays,
                HolidayBonuses = dto.HolidayBonuses,
                OtherBenefits = dto.OtherBenefits,
                SourceUrl = string.IsNullOrWhiteSpace(dto.SourceUrl) ? "#" : dto.SourceUrl,
                Platform = Platforms.Normalize(dto.Platform),
                ExternalId = string.IsNullOrWhiteSpace(dto.ExternalId) ? Guid.NewGuid().ToString() : dto.ExternalId,
                PostedDate = parsedDate,
                CreatedAt = DateTime.UtcNow,
                LastScrapedAt = DateTime.UtcNow,
                JobInfo = dto.JobInfo,
                Gender = dto.Gender,
                Vacancies = dto.Vacancies,
                WorkingFormat = dto.WorkingFormat,
                AgeRequirement = dto.AgeRequirement,
                Experience = dto.Experience,
                ExperienceLevel = dto.ExperienceLevel,
                SeniorityLevel = dto.SeniorityLevel,
                Occupations = dto.Occupations ?? Array.Empty<string>(),
                Industry = string.IsNullOrWhiteSpace(dto.Industry) ? null : dto.Industry.Trim(),
                ExpiresAt = dto.ExpiresAt.HasValue ? DateTime.SpecifyKind(dto.ExpiresAt.Value, DateTimeKind.Utc) : null,
                ExpiryIsEstimated = dto.ExpiryIsEstimated
            };
        }
    }
}
