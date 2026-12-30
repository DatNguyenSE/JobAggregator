using JobAggregator.Application.Abstractions;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;

namespace JobAggregator.Infrastructure.Security;

/// <summary>
/// AWS KMS key named by GMAIL_TOKEN_KMS_KEY_ID. The account id is the encryption context, so a token copied to
/// another account's row cannot be decrypted.
/// </summary>
public sealed class KmsTokenProtector(IAmazonKeyManagementService kms) : ITokenProtector
{
    public const string KeyVariable = "GMAIL_TOKEN_KMS_KEY_ID";

    private readonly string? keyId =
        Environment.GetEnvironmentVariable(KeyVariable) is { Length: > 0 } id ? id : null;

    public bool IsConfigured => keyId != null;

    public async Task<string> ProtectAsync(string token, Guid accountId, CancellationToken ct)
    {
        using var plain = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(token));
        var response = await kms.EncryptAsync(new EncryptRequest
        {
            KeyId = keyId ?? throw new InvalidOperationException($"{KeyVariable} is not configured."),
            Plaintext = plain, EncryptionContext = Context(accountId)
        }, ct);
        return "kms:" + Convert.ToBase64String(response.CiphertextBlob.ToArray());
    }

    public async Task<string> UnprotectAsync(string protectedToken, Guid accountId, CancellationToken ct)
    {
        if (!protectedToken.StartsWith("kms:", StringComparison.Ordinal))
            throw new InvalidOperationException("Unknown token format.");
        using var blob = new MemoryStream(Convert.FromBase64String(protectedToken[4..]));
        var response = await kms.DecryptAsync(new DecryptRequest
        {
            CiphertextBlob = blob, KeyId = keyId, EncryptionContext = Context(accountId)
        }, ct);
        return System.Text.Encoding.UTF8.GetString(response.Plaintext.ToArray());
    }

    private static Dictionary<string, string> Context(Guid accountId) =>
        new() { ["purpose"] = "gmail-refresh-token", ["account"] = accountId.ToString("N") };
}
