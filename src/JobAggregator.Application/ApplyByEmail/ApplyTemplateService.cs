using JobAggregator.Application.Abstractions;

namespace JobAggregator.Application.ApplyByEmail;

/// <summary>The account's cover letter template. Saving an empty text removes it.</summary>
public interface IApplyTemplateService
{
    Task<string?> GetAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Saves the template; false when it is longer than <see cref="ApplyTemplateService.MaxLength"/>.</summary>
    Task<bool> SaveAsync(Guid accountId, string? body, CancellationToken ct = default);
}

/// <inheritdoc cref="IApplyTemplateService"/>
public sealed class ApplyTemplateService(IApplyTemplateRepository templates) : IApplyTemplateService
{
    public const int MaxLength = 5000;

    public Task<string?> GetAsync(Guid accountId, CancellationToken ct = default) => templates.FindBodyAsync(accountId, ct);

    public async Task<bool> SaveAsync(Guid accountId, string? body, CancellationToken ct = default)
    {
        var text = (body ?? "").Replace("\0", "").Replace("\r\n", "\n").Trim();
        if (text.Length > MaxLength) return false;
        if (text.Length == 0)
        {
            await templates.DeleteAsync(accountId, ct);
            return true;
        }
        await templates.SaveAsync(accountId, text, DateTime.UtcNow, ct);
        return true;
    }
}
