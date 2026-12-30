using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Abstractions;

/// <summary>The plans and their limits (Free, Pro).</summary>
public interface IPlanPolicyRepository
{
    Task<List<PlanPolicy>> ListAsync(CancellationToken ct = default);

    Task<PlanPolicy> GetAsync(string code, CancellationToken ct = default);

    /// <summary>Tracked: change it and save with the unit of work. <c>Version</c> guards against lost updates.</summary>
    Task<PlanPolicy> GetForUpdateAsync(string code, CancellationToken ct = default);
}

/// <summary>The one row of catalog settings. Before the first save there is none.</summary>
public interface ICatalogSettingsRepository
{
    Task<CatalogSettings?> FindAsync(CancellationToken ct = default);

    /// <summary>Tracked: change it and save with the unit of work. <c>Version</c> guards against lost updates.</summary>
    Task<CatalogSettings?> FindForUpdateAsync(CancellationToken ct = default);

    void Add(CatalogSettings settings);
}

/// <summary>The audit log of administrator actions. Entries are only ever added.</summary>
public interface IAdminAuditRepository
{
    void Add(AdminAudit entry);
}
