using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;

namespace JobAggregator.Presentation.Auth;

internal static class AdminUserEmails
{
    // Display only: email is never used to merge accounts or grant access.
    public static async Task<Dictionary<string, string?>> ReadAsync(IEnumerable<string> subjects,
        IConfiguration config, CancellationToken ct)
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
                catch (AmazonCognitoIdentityProviderException) { /* Keep the account identifiable by sub. */ }
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* Display enrichment is optional. */ }
        return result.ToDictionary(x => x.Key, x => (string?)x.Value);
    }
}
