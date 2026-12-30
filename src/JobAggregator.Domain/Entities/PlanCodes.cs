namespace JobAggregator.Domain.Entities;

/// <summary>
/// Membership plans, as stored in <see cref="PlanPolicy.Code"/> and <see cref="UserSubscription.PlanCode"/>
/// (check constraint CK_PlanPolicy_Code).
/// </summary>
public static class PlanCodes
{
    public const string Free = "Free";
    public const string Pro = "Pro";

    public static bool IsKnown(string? code) => code is Free or Pro;
}
