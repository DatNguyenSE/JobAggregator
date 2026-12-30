using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Admin;

/// <summary>
/// Every administrative change needs a reason and leaves an <see cref="AdminAudit"/> row with the values before
/// and after. The row is added to the same transaction as the change, so neither exists without the other.
/// </summary>
internal static class AdminAuditLog
{
    private const int MaxReasonLength = 500;

    /// <summary>A reason is required and holds at most 500 characters.</summary>
    public static bool IsValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxReasonLength;

    public static AdminAudit Entry(string actorSub, string action, string target, string reason, string before, string after) => new()
    {
        ActorSub = actorSub, Action = action, Target = target, Reason = reason.Trim(),
        BeforeJson = before, AfterJson = after
    };
}
