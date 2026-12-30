using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAggregator.Infrastructure.Persistence.Repositories;

public sealed class PlanPolicyRepository(AppDbContext db) : IPlanPolicyRepository
{
    public Task<List<PlanPolicy>> ListAsync(CancellationToken ct = default) =>
        db.PlanPolicies.AsNoTracking().OrderBy(p => p.Code).ToListAsync(ct);

    public Task<PlanPolicy> GetAsync(string code, CancellationToken ct = default) =>
        db.PlanPolicies.AsNoTracking().SingleAsync(p => p.Code == code, ct);

    public Task<PlanPolicy> GetForUpdateAsync(string code, CancellationToken ct = default) =>
        db.PlanPolicies.SingleAsync(p => p.Code == code, ct);
}

public sealed class CatalogSettingsRepository(AppDbContext db) : ICatalogSettingsRepository
{
    public Task<CatalogSettings?> FindAsync(CancellationToken ct = default) =>
        db.CatalogSettings.AsNoTracking().SingleOrDefaultAsync(ct);

    public Task<CatalogSettings?> FindForUpdateAsync(CancellationToken ct = default) =>
        db.CatalogSettings.SingleOrDefaultAsync(ct);

    public void Add(CatalogSettings settings) => db.CatalogSettings.Add(settings);
}

public sealed class AdminAuditRepository(AppDbContext db) : IAdminAuditRepository
{
    public void Add(AdminAudit entry) => db.AdminAudits.Add(entry);
}
