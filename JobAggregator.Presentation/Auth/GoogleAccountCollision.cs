using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;

namespace JobAggregator.Presentation.Auth;

internal static class GoogleAccountCollision
{
    public static async Task<(string Email, bool HasPasswordAccount)?> CheckAsync(string sub,
        IConfiguration configuration, CancellationToken cancellationToken, ILogger? logger = null)
    {
        var pool = configuration["Cognito:UserPoolId"];
        if (string.IsNullOrWhiteSpace(pool) || !Guid.TryParse(sub, out _)) return null;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var client = new AmazonCognitoIdentityProviderClient();
        var source = await FindAsync($"sub = \"{sub}\"", user => Attribute(user, "sub") == sub);
        var email = source is null ? null : Attribute(source, "email")?.Trim();
        if (email is not { Length: > 0 and <= 320 }) return null;

        var escapedEmail = email.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var match = await FindAsync($"email = \"{escapedEmail}\"", user =>
            user.UserStatus == UserStatusType.CONFIRMED &&
            Attribute(user, "sub") != sub &&
            string.Equals(Attribute(user, "email"), email, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Attribute(user, "email_verified"), "true", StringComparison.OrdinalIgnoreCase));
        return (email, match is not null);

        async Task<UserType?> FindAsync(string filter, Func<UserType, bool> matches)
        {
            try
            {
                string? next = null;
                do
                {
                    var response = await client.ListUsersAsync(new ListUsersRequest
                    {
                        UserPoolId = pool, Filter = filter, PaginationToken = next,
                    }, deadline.Token);
                    var found = response.Users.FirstOrDefault(matches);
                    if (found is not null) return found;
                    next = response.PaginationToken;
                } while (!string.IsNullOrEmpty(next));
                return null;
            }
            // The caller treats "could not check" (null) and "no collision" (null) the same way by
            // design, but a misconfigured AWS account/region should be visible in logs, not silent.
            catch (AmazonCognitoIdentityProviderException ex)
            {
                logger?.LogWarning(ex, "Could not query Cognito for Google account collision (pool {Pool}): {ErrorCode}",
                    pool, ex.ErrorCode);
                throw;
            }
        }
    }

    private static string? Attribute(UserType user, string name) =>
        user.Attributes.FirstOrDefault(attribute => attribute.Name == name)?.Value;
}
