using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;

namespace JobAggregator.Presentation.Auth;

internal static class AdminUserEmails
{
    // Display only: email is never used to merge accounts or grant access.
    public static async Task<Dictionary<string, string?>> ReadAsync(IEnumerable<string> subjects,
        IConfiguration config, CancellationToken ct, ILogger? logger = null)
    {
        var result = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        var pool = config["Cognito:UserPoolId"];
        if (string.IsNullOrWhiteSpace(pool)) return new();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var client = new AmazonCognitoIdentityProviderClient();
        try
        {
            await Parallel.ForEachAsync(subjects.Distinct(), new ParallelOptions {
                MaxDegreeOfParallelism = 4, CancellationToken = deadline.Token
            }, async (sub, token) => {
                if (!Guid.TryParse(sub, out _)) return;
                try
                {
                    string? next = null;
                    do
                    {
                        var response = await client.ListUsersAsync(new ListUsersRequest {
                            UserPoolId = pool, Filter = $"sub = \"{sub}\"", Limit = 2,
                            PaginationToken = next
                        }, token);
                        var user = response.Users.FirstOrDefault(u => u.Attributes.Any(a => a.Name == "sub" && a.Value == sub));
                        var email = user?.Attributes.FirstOrDefault(a => a.Name == "email")?.Value;
                        if (!string.IsNullOrWhiteSpace(email)) { result[sub] = email; return; }
                        next = response.PaginationToken;
                    } while (!string.IsNullOrEmpty(next));
                }
                // Keep the account identifiable by sub even when Cognito cannot be reached; log so a
                // misconfigured AWS account/credentials (wrong profile, wrong region) is visible instead of
                // silently leaving every email blank.
                catch (AmazonCognitoIdentityProviderException ex)
                {
                    logger?.LogWarning(ex, "Could not read the Cognito email for sub {Sub} (pool {Pool}): {ErrorCode}",
                        sub, pool, ex.ErrorCode);
                }
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger?.LogWarning("Timed out reading Cognito emails for {Count} subjects (pool {Pool}).",
                subjects.Count(), pool);
        }
        return result.ToDictionary(x => x.Key, x => (string?)x.Value);
    }

    public readonly record struct Profile(string? DisplayName, string? AvatarUrl);

    /// <summary>Display name ("name") and avatar ("picture") Cognito/Google holds for one sub, if any.</summary>
    public static async Task<Profile?> ReadProfileAsync(string sub, IConfiguration config, CancellationToken ct,
        ILogger? logger = null)
    {
        var pool = config["Cognito:UserPoolId"];
        if (string.IsNullOrWhiteSpace(pool) || !Guid.TryParse(sub, out _)) return null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var client = new AmazonCognitoIdentityProviderClient();
        try
        {
            string? next = null;
            do
            {
                var response = await client.ListUsersAsync(new ListUsersRequest
                {
                    UserPoolId = pool, Filter = $"sub = \"{sub}\"", Limit = 2, PaginationToken = next,
                }, deadline.Token);
                var user = response.Users.FirstOrDefault(u => u.Attributes.Any(a => a.Name == "sub" && a.Value == sub));
                if (user is not null)
                {
                    string? Attribute(string name) => user.Attributes.FirstOrDefault(a => a.Name == name)?.Value;
                    return new Profile(Attribute("name"), Attribute("picture"));
                }
                next = response.PaginationToken;
            } while (!string.IsNullOrEmpty(next));
            return null;
        }
        catch (AmazonCognitoIdentityProviderException ex)
        {
            logger?.LogWarning(ex, "Could not read the Cognito profile for sub {Sub} (pool {Pool}): {ErrorCode}",
                sub, pool, ex.ErrorCode);
            return null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger?.LogWarning("Timed out reading the Cognito profile for sub {Sub} (pool {Pool}).", sub, pool);
            return null;
        }
    }
}
