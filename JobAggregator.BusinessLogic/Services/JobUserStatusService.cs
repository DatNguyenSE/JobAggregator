using System.Linq.Expressions;
using JobAggregator.BusinessLogic.DTOs;
using JobAggregator.DataAccess.Data;
using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.BusinessLogic.Services;

public enum JobStatusChange { Saved, Cleared, InvalidStatus, AccountInactive, JobNotFound }

/// <summary>
/// An account's own mark on a job ("applied" or "rejected"). Marks are private: each account only reads and
/// changes its own rows, keyed by the Cognito "sub" of the caller.
/// </summary>
public sealed class JobUserStatusService(AppDbContext db)
{
    /// <summary>The filter value for jobs the caller has not marked.</summary>
    public const string Unmarked = "none";

    /// <summary>The active account id behind a Cognito sub, or null.</summary>
    public Task<Guid?> AccountIdAsync(string? ownerSub, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(ownerSub)
            ? Task.FromResult<Guid?>(null)
            : db.AppUsers.AsNoTracking()
                .Where(user => user.CognitoSub == ownerSub && user.Status == AppUserStatus.Active)
                .Select(user => (Guid?)user.Id).SingleOrDefaultAsync(ct);

    /// <summary>Sets, changes or (with a null status) clears the caller's mark on a job.</summary>
    public async Task<JobStatusChange> SetAsync(string ownerSub, Guid jobId, string? status, CancellationToken ct = default)
    {
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();
        if (status is not null && !UserJobStatus.IsValid(status)) return JobStatusChange.InvalidStatus;
        var accountId = await AccountIdAsync(ownerSub, ct);
        if (accountId is not Guid userId) return JobStatusChange.AccountInactive;
        if (!await db.JobPosts.AnyAsync(job => job.Id == jobId, ct)) return JobStatusChange.JobNotFound;

        if (status is null)
        {
            await db.UserJobStatuses.Where(row => row.AppUserId == userId && row.JobPostId == jobId).ExecuteDeleteAsync(ct);
            return JobStatusChange.Cleared;
        }
        var now = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserJobStatuses" ("AppUserId", "JobPostId", "Status", "CreatedAt", "UpdatedAt")
            VALUES ({userId}, {jobId}, {status}, {now}, {now})
            ON CONFLICT ("AppUserId", "JobPostId") DO UPDATE SET
                "Status" = EXCLUDED."Status", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, ct);
        return JobStatusChange.Saved;
    }

    /// <summary>Fills <see cref="JobPostDto.UserStatus"/> for the caller with one query for the whole page.</summary>
    public async Task AttachAsync(string? ownerSub, IReadOnlyCollection<JobPostDto> jobs, CancellationToken ct = default)
    {
        if (jobs.Count == 0) return;
        var accountId = await AccountIdAsync(ownerSub, ct);
        if (accountId is not Guid userId) return;
        var ids = jobs.Select(job => job.Id).Distinct().ToList();
        var marks = await db.UserJobStatuses.AsNoTracking()
            .Where(row => row.AppUserId == userId && ids.Contains(row.JobPostId))
            .ToDictionaryAsync(row => row.JobPostId, row => row.Status, ct);
        foreach (var job in jobs) job.UserStatus = marks.GetValueOrDefault(job.Id);
    }

    /// <summary>Canonical filter values (none, applied, rejected). Throws on an unknown value.</summary>
    public static string[] NormalizeFilter(string[]? values)
    {
        var result = (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (result.Any(value => value != Unmarked && !UserJobStatus.IsValid(value)))
            throw new ArgumentException("Trạng thái ứng tuyển không hợp lệ. Dùng none, applied hoặc rejected.");
        return result;
    }

    /// <summary>
    /// SQL filter keeping jobs whose mark by <paramref name="accountId"/> is one of <paramref name="wanted"/>.
    /// Without an account every job counts as unmarked.
    /// </summary>
    public Expression<Func<JobPost, bool>> Predicate(Guid? accountId, string[] wanted)
    {
        var marks = wanted.Where(UserJobStatus.IsValid).ToArray();
        var unmarked = wanted.Contains(Unmarked);
        if (accountId is not Guid userId) return unmarked ? job => true : job => false;
        var rows = db.UserJobStatuses;
        if (unmarked && marks.Length == 0)
            return job => !rows.Any(row => row.AppUserId == userId && row.JobPostId == job.Id);
        if (!unmarked)
            return job => rows.Any(row => row.AppUserId == userId && row.JobPostId == job.Id && marks.Contains(row.Status));
        return job => !rows.Any(row => row.AppUserId == userId && row.JobPostId == job.Id && !marks.Contains(row.Status));
    }
}
