using Microsoft.AspNetCore.DataProtection;
using JobAggregator.Application.Abstractions;
using JobAggregator.Infrastructure.Security;

namespace JobAggregator.Presentation.Apply;

/// <summary>
/// Development only, when no KMS key is set: ASP.NET Core Data Protection with the machine's local key ring.
/// Tokens saved this way cannot be read by a deployed Lambda, which always uses KMS.
/// </summary>
internal sealed class DevelopmentTokenProtector(IDataProtectionProvider provider) : ITokenProtector
{
    /// <summary>True on a developer machine that has no KMS key configured.</summary>
    public static bool IsNeeded(IHostEnvironment environment) =>
        environment.IsDevelopment() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(KmsTokenProtector.KeyVariable));

    public bool IsConfigured => true;

    public Task<string> ProtectAsync(string token, Guid accountId, CancellationToken ct) =>
        Task.FromResult("dev:" + Protector(accountId).Protect(token));

    public Task<string> UnprotectAsync(string protectedToken, Guid accountId, CancellationToken ct) =>
        protectedToken.StartsWith("dev:", StringComparison.Ordinal)
            ? Task.FromResult(Protector(accountId).Unprotect(protectedToken[4..]))
            : throw new InvalidOperationException("Unknown token format.");

    private IDataProtector Protector(Guid accountId) =>
        provider.CreateProtector("gmail-refresh-token", accountId.ToString("N"));
}
