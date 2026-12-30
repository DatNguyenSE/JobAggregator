using System.Text.Json;
using JobAggregator.Application.Catalog;
using JobAggregator.Application.Scraping;
using JobAggregator.Application.Abstractions;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Admin;

public enum SettingsChange
{
    Changed,
    /// <summary>The default expiry is out of range, or the reason is missing.</summary>
    InvalidExpiryOrReason,
    /// <summary>The maximum post age is out of range.</summary>
    InvalidMaxPostAge,
    /// <summary>The settings changed since the client read them.</summary>
    Stale
}

/// <summary>The saved settings and how many estimated deadlines were recalculated by the change.</summary>
public sealed record CatalogSettingsSaved(int Id, int DefaultExpiryDays, int MaxPostAgeDays, int Version,
    DateTime UpdatedAt, int RecalculatedJobs);

public sealed record SettingsChangeResult(SettingsChange Outcome, CatalogSettingsSaved? Settings = null);

/// <summary>
/// The catalog settings an administrator can tune: how long a job without a stated deadline stays open, and how
/// old a Facebook post may be to be considered at all.
/// </summary>
public interface ICatalogSettingsService
{
    /// <summary>The stored settings, or the defaults before the first save.</summary>
    Task<CatalogSettings> ReadAsync(CancellationToken ct);

    /// <summary>
    /// Saves the settings, guarded by their version, with a reason written to the audit log. A new default expiry
    /// moves every estimated deadline.
    /// </summary>
    Task<SettingsChangeResult> UpdateAsync(string actorSub, int defaultExpiryDays, int? maxPostAgeDays, int version,
        string? reason, CancellationToken ct);
}

/// <inheritdoc cref="ICatalogSettingsService"/>
public sealed class CatalogSettingsService(ICatalogSettingsRepository store, IJobPostRepository jobs, IAdminAuditRepository audits,
    IUnitOfWork unitOfWork, ICatalogCache? cache = null) : ICatalogSettingsService
{
    /// <summary>The stored settings. Before the first save there is no row: the defaults are returned with version 0.</summary>
    public async Task<CatalogSettings> ReadAsync(CancellationToken ct) =>
        await store.FindAsync(ct)
        ?? new CatalogSettings { Version = 0, UpdatedAt = DateTime.UtcNow };

    /// <summary>
    /// Saves the settings and recalculates the deadlines that were estimated from the old value. Deadlines a source
    /// stated itself are left alone. A null <paramref name="maxPostAgeDays"/> keeps the stored value.
    /// </summary>
    public async Task<SettingsChangeResult> UpdateAsync(string actorSub, int defaultExpiryDays, int? maxPostAgeDays, int version,
        string? reason, CancellationToken ct)
    {
        if (defaultExpiryDays is < CatalogSettings.MinExpiryDays or > CatalogSettings.MaxExpiryDays ||
            !AdminAuditLog.IsValidReason(reason))
            return new SettingsChangeResult(SettingsChange.InvalidExpiryOrReason);
        if (maxPostAgeDays is { } maxAge && !FreshnessPolicy.IsValidMaxPostAge(maxAge))
            return new SettingsChangeResult(SettingsChange.InvalidMaxPostAge);

        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var row = await store.FindForUpdateAsync(ct);
        if (row == null)
        {
            row = new CatalogSettings { Version = 0 };
            store.Add(row);
        }
        if (row.Version != version) return new SettingsChangeResult(SettingsChange.Stale);

        var before = JsonSerializer.Serialize(row);
        row.DefaultExpiryDays = defaultExpiryDays;
        if (maxPostAgeDays is { } newMaxAge) row.MaxPostAgeDays = newMaxAge;
        row.Version++;
        row.UpdatedAt = DateTime.UtcNow;
        audits.Add(AdminAuditLog.Entry(actorSub, "catalog.settings.update", "CatalogSettings", reason!, before,
            JsonSerializer.Serialize(row)));
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            // Estimated deadlines follow the setting. Deadlines a source stated itself are left alone.
            var recalculated = await jobs.RecalculateEstimatedExpiryAsync(row.DefaultExpiryDays, ct);
            await tx.CommitAsync(ct);
            // The new deadlines change which jobs count as open. The change is saved, so this no longer follows
            // the request's cancellation.
            if (cache is not null) await cache.JobsChangedAsync(CancellationToken.None);
            return new SettingsChangeResult(SettingsChange.Changed, new CatalogSettingsSaved(
                row.Id, row.DefaultExpiryDays, row.MaxPostAgeDays, row.Version, row.UpdatedAt, recalculated));
        }
        catch (ConcurrencyConflictException)
        {
            return new SettingsChangeResult(SettingsChange.Stale);
        }
    }
}
