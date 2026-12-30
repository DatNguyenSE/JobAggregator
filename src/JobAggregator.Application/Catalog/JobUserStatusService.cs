using JobAggregator.Application.DTOs;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Catalog.Search;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Catalog;

public enum JobStatusChange { Saved, Cleared, InvalidStatus, AccountInactive, JobNotFound }

/// <summary>
/// An account's own mark on a job ("applied" or "rejected"). Marks are private: each account only reads and
/// changes its own rows, keyed by the Cognito "sub" of the caller.
/// </summary>
public interface IJobUserStatusService
{
    /// <summary>The active account id behind a Cognito sub, or null.</summary>
    Task<Guid?> AccountIdAsync(string? ownerSub, CancellationToken ct = default);

    /// <summary>Sets, changes or (with a null status) clears the caller's mark on a job.</summary>
    Task<JobStatusChange> SetAsync(string ownerSub, Guid jobId, string? status, CancellationToken ct = default);

    /// <summary>Fills <see cref="JobPostDto.UserStatus"/> for the caller with one query for the whole page.</summary>
    Task AttachAsync(string? ownerSub, IReadOnlyCollection<JobPostDto> jobs, CancellationToken ct = default);
}

/// <inheritdoc cref="IJobUserStatusService"/>
public sealed class JobUserStatusService(IAccountRepository accounts, IJobPostRepository jobPosts, IUserJobRepository userJobs)
    : IJobUserStatusService
{
    /// <summary>The filter value for jobs the caller has not marked.</summary>
    public const string Unmarked = "none";

    public Task<Guid?> AccountIdAsync(string? ownerSub, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(ownerSub)
            ? Task.FromResult<Guid?>(null)
            : accounts.FindActiveIdAsync(ownerSub, ct);

    public async Task<JobStatusChange> SetAsync(string ownerSub, Guid jobId, string? status, CancellationToken ct = default)
    {
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();
        if (status is not null && !UserJobStatus.IsValid(status)) return JobStatusChange.InvalidStatus;
        var accountId = await AccountIdAsync(ownerSub, ct);
        if (accountId is not Guid userId) return JobStatusChange.AccountInactive;
        if (!await jobPosts.ExistsAsync(jobId, ct)) return JobStatusChange.JobNotFound;

        if (status is null)
        {
            await userJobs.ClearStatusAsync(userId, jobId, ct);
            return JobStatusChange.Cleared;
        }
        await userJobs.SetStatusAsync(userId, jobId, status, DateTime.UtcNow, ct);
        return JobStatusChange.Saved;
    }

    public async Task AttachAsync(string? ownerSub, IReadOnlyCollection<JobPostDto> jobs, CancellationToken ct = default)
    {
        if (jobs.Count == 0) return;
        var accountId = await AccountIdAsync(ownerSub, ct);
        if (accountId is not Guid userId) return;
        var marks = await userJobs.StatusesAsync(userId, jobs.Select(job => job.Id).Distinct().ToList(), ct);
        foreach (var job in jobs) job.UserStatus = marks.GetValueOrDefault(job.Id);
    }

    /// <summary>Canonical filter values (none, applied, rejected). Throws on an unknown value.</summary>
    public static string[] NormalizeFilter(string[]? values)
    {
        var result = (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (result.Any(value => value != Unmarked && !UserJobStatus.IsValid(value)))
            throw new ScrapeValidationException("Trạng thái ứng tuyển không hợp lệ. Dùng none, applied hoặc rejected.");
        return result;
    }

    /// <summary>
    /// The search condition keeping jobs whose mark by <paramref name="accountId"/> is one of
    /// <paramref name="wanted"/> (<see cref="Unmarked"/> for no mark). Without an account every job counts as unmarked.
    /// </summary>
    public static UserMarkFilter MarkFilter(Guid? accountId, string[] wanted) =>
        new(accountId, wanted.Where(UserJobStatus.IsValid).ToArray(), wanted.Contains(Unmarked));
}
