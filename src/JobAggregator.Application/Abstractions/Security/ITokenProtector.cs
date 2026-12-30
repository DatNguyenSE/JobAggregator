namespace JobAggregator.Application.Abstractions;

/// <summary>Encrypts a Gmail refresh token at rest, bound to its account.</summary>
public interface ITokenProtector
{
    bool IsConfigured { get; }

    Task<string> ProtectAsync(string token, Guid accountId, CancellationToken ct);

    Task<string> UnprotectAsync(string protectedToken, Guid accountId, CancellationToken ct);
}
