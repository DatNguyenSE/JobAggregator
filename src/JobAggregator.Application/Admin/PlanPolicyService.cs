using System.Text.Json;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using JobAggregator.Application.Scraping;

namespace JobAggregator.Application.Admin;

public enum PolicyChange
{
    Changed,
    /// <summary>A limit is out of range, or the reason is missing.</summary>
    Invalid,
    /// <summary>The policy changed since the client read it.</summary>
    Stale
}

public sealed record PolicyChangeResult(PolicyChange Outcome, PlanPolicy? Policy = null);

/// <summary>
/// The limits of each plan (<see cref="PlanPolicy"/>). Only the Pro policy can be changed; a change applies to the
/// next run, without a deploy, and is written to <see cref="AdminAudit"/> in the same transaction.
/// </summary>
public interface IPlanPolicyService
{
    Task<List<PlanPolicy>> ListAsync(CancellationToken ct);

    /// <summary>
    /// Changes the Pro limits, guarded by the policy's version, with a reason written to the audit log. A null
    /// switch or daily job limit keeps the stored value.
    /// </summary>
    Task<PolicyChangeResult> ChangeProAsync(string actorSub, int facebookGroupLimit, int postsPerRun, bool? scrapingEnabled,
        int version, string? reason, CancellationToken ct, int? facebookJobsPerDay = null, int? vieclam24hJobsPerDay = null);
}

/// <inheritdoc cref="IPlanPolicyService"/>
public sealed class PlanPolicyService(IPlanPolicyRepository policies, IAdminAuditRepository audits, IUnitOfWork unitOfWork)
    : IPlanPolicyService
{
    /// <summary>Upper bound of the daily group limit; the same as the check constraint CK_PlanPolicy_Limits.</summary>
    private const int MaxFacebookGroupLimit = 1000;

    /// <summary>Upper bound of a daily job limit; the same as the check constraint CK_PlanPolicy_DailyJobs.</summary>
    public const int MaxJobsPerDay = 10000;

    public Task<List<PlanPolicy>> ListAsync(CancellationToken ct) => policies.ListAsync(ct);

    /// <summary>
    /// Changes the limits of the Pro plan and whether Pro accounts may start new runs (ADMIN-03). The client sends
    /// the version it last read; a different stored version means another administrator saved meanwhile, and
    /// nothing is written. A null <paramref name="scrapingEnabled"/> keeps the stored switch.
    /// </summary>
    public async Task<PolicyChangeResult> ChangeProAsync(string actorSub, int facebookGroupLimit, int postsPerRun,
        bool? scrapingEnabled, int version, string? reason, CancellationToken ct, int? facebookJobsPerDay = null,
        int? vieclam24hJobsPerDay = null)
    {
        if (facebookGroupLimit is < 1 or > MaxFacebookGroupLimit ||
            postsPerRun is < 1 or > ScrapeRunService.MaxJobsPerRun || !AdminAuditLog.IsValidReason(reason) ||
            facebookJobsPerDay is < 1 or > MaxJobsPerDay || vieclam24hJobsPerDay is < 1 or > MaxJobsPerDay)
            return new PolicyChangeResult(PolicyChange.Invalid);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var policy = await policies.GetForUpdateAsync(PlanCodes.Pro, ct);
        if (policy.Version != version) return new PolicyChangeResult(PolicyChange.Stale);

        var before = JsonSerializer.Serialize(policy);
        policy.FacebookGroupLimit = facebookGroupLimit;
        policy.PostsPerRun = postsPerRun;
        if (scrapingEnabled is { } enabled) policy.ScrapingEnabled = enabled;
        if (facebookJobsPerDay is { } facebookJobs) policy.FacebookJobsPerDay = facebookJobs;
        if (vieclam24hJobsPerDay is { } vieclam24hJobs) policy.Vieclam24hJobsPerDay = vieclam24hJobs;
        policy.Version++;
        audits.Add(AdminAuditLog.Entry(actorSub, "policy.update", PlanCodes.Pro, reason!, before,
            JsonSerializer.Serialize(policy)));
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (ConcurrencyConflictException)
        {
            // Version is a concurrency token: another administrator saved between the read and the write.
            return new PolicyChangeResult(PolicyChange.Stale);
        }
        return new PolicyChangeResult(PolicyChange.Changed, policy);
    }
}
