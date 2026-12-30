using System.Collections.Concurrent;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Runtime;
using JobAggregator.Application.Accounts;

namespace JobAggregator.Presentation.Auth;

/// <summary>
/// The Cognito user pool behind <see cref="IIdentityDirectory"/>. This is the only class of the API that calls
/// the Cognito admin API. It lives for one request and creates its client on first use.
/// </summary>
internal sealed class CognitoIdentityDirectory(IConfiguration config, ILogger<CognitoIdentityDirectory> logger)
    : IIdentityDirectory, IDisposable
{
    private const string UserPoolSetting = "Cognito:UserPoolId";
    /// <summary>Longest email address accepted from Cognito (RFC 5321).</summary>
    private const int MaxEmailLength = 320;
    /// <summary>A lookup that only improves what is shown must not hold up the request for longer than this.</summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    private AmazonCognitoIdentityProviderClient? client;

    private AmazonCognitoIdentityProviderClient Client => client ??= CognitoClients.Create();

    public void Dispose() => client?.Dispose();

    public void EnsureConfigured() => RequirePool();

    public async Task<string?> ReadEmailAsync(string sub, CancellationToken ct)
    {
        try
        {
            var emails = await ReadEmailsAsync([sub], ct);
            return emails.GetValueOrDefault(sub);
        }
        catch (AmazonClientException ex)
        {
            logger.LogWarning("Could not look up the Cognito email ({ErrorType}).", ex.GetType().Name);
            return null;
        }
    }

    public async Task<Dictionary<string, string?>> ReadEmailsAsync(IEnumerable<string> subjects, CancellationToken ct)
    {
        var result = new ConcurrentDictionary<string, string>();
        var pool = config[UserPoolSetting];
        if (string.IsNullOrWhiteSpace(pool)) return new();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(ReadTimeout);
        var cognito = Client;
        try
        {
            await Parallel.ForEachAsync(subjects.Distinct(), new ParallelOptions
            {
                MaxDegreeOfParallelism = 4, CancellationToken = deadline.Token
            }, async (sub, token) =>
            {
                if (!Guid.TryParse(sub, out _)) return;
                try
                {
                    string? next = null;
                    do
                    {
                        var response = await cognito.ListUsersAsync(new ListUsersRequest
                        {
                            UserPoolId = pool, Filter = $"sub = \"{sub}\"", Limit = 2, PaginationToken = next
                        }, token);
                        var user = response.Users.FirstOrDefault(u => Attribute(u, "sub") == sub);
                        var email = user is null ? null : Attribute(user, "email");
                        if (!string.IsNullOrWhiteSpace(email)) { result[sub] = email; return; }
                        next = response.PaginationToken;
                    } while (!string.IsNullOrEmpty(next));
                }
                // Keep the account identifiable by sub even when Cognito cannot be reached; log so a
                // misconfigured AWS account/credentials (wrong profile, wrong region) is visible instead of
                // silently leaving every email blank.
                catch (AmazonCognitoIdentityProviderException ex)
                {
                    logger.LogWarning(ex, "Could not read the Cognito email for sub {Sub} (pool {Pool}): {ErrorCode}",
                        sub, pool, ex.ErrorCode);
                }
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Timed out reading Cognito emails for {Count} subjects (pool {Pool}).",
                subjects.Count(), pool);
        }
        return result.ToDictionary(x => x.Key, x => (string?)x.Value);
    }

    /// <summary>Display name ("name") and avatar ("picture") Cognito/Google holds for one sub, if any.</summary>
    public async Task<IdentityProfile?> ReadProfileAsync(string sub, CancellationToken ct)
    {
        var pool = config[UserPoolSetting];
        if (string.IsNullOrWhiteSpace(pool) || !Guid.TryParse(sub, out _)) return null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(ReadTimeout);
        try
        {
            var user = await FindUserAsync(pool, $"sub = \"{sub}\"", u => Attribute(u, "sub") == sub, deadline.Token, limit: 2);
            return user is null ? null : new IdentityProfile(Attribute(user, "name"), Attribute(user, "picture"));
        }
        catch (AmazonCognitoIdentityProviderException ex)
        {
            logger.LogWarning(ex, "Could not read the Cognito profile for sub {Sub} (pool {Pool}): {ErrorCode}",
                sub, pool, ex.ErrorCode);
            return null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Timed out reading the Cognito profile for sub {Sub} (pool {Pool}).", sub, pool);
            return null;
        }
    }

    public async Task<GoogleSignIn?> CheckGoogleSignInAsync(string sub, CancellationToken ct)
    {
        try
        {
            return await FindGoogleSignInAsync(sub, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is AmazonServiceException or AmazonClientException or OperationCanceledException or HttpRequestException)
        {
            logger.LogWarning("Could not check the Cognito account before provisioning ({ErrorType}).", ex.GetType().Name);
            return null;
        }
    }

    public async Task<bool> IsAdministratorAsync(string sub, CancellationToken ct)
    {
        var groups = await Client.AdminListGroupsForUserAsync(new AdminListGroupsForUserRequest
        {
            UserPoolId = RequirePool(), Username = sub
        }, ct);
        return groups.Groups.Any(g => g.GroupName == CognitoAuthentication.AdminRole);
    }

    public async Task<IdentityError?> SetEnabledAsync(string sub, bool enabled, CancellationToken ct)
    {
        var pool = RequirePool();
        try
        {
            if (enabled)
                await Client.AdminEnableUserAsync(new AdminEnableUserRequest { UserPoolId = pool, Username = sub }, ct);
            else
                await Client.AdminDisableUserAsync(new AdminDisableUserRequest { UserPoolId = pool, Username = sub }, ct);
            return null;
        }
        catch (Exception ex) when (ex is AmazonCognitoIdentityProviderException or AmazonServiceException or AmazonClientException)
        {
            return new IdentityError((ex as AmazonServiceException)?.ErrorCode ?? ex.GetType().Name, ex.Message);
        }
    }

    /// <summary>
    /// The email of a Google sign-in and whether a confirmed account with a verified email already uses it.
    /// Null when the pool is not configured or the sign-in has no usable email.
    /// </summary>
    private async Task<GoogleSignIn?> FindGoogleSignInAsync(string sub, CancellationToken ct)
    {
        var pool = config[UserPoolSetting];
        if (string.IsNullOrWhiteSpace(pool) || !Guid.TryParse(sub, out _)) return null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(ReadTimeout);
        try
        {
            var source = await FindUserAsync(pool, $"sub = \"{sub}\"", user => Attribute(user, "sub") == sub, deadline.Token);
            var email = source is null ? null : Attribute(source, "email")?.Trim();
            if (email is not { Length: > 0 and <= MaxEmailLength }) return null;
            var escapedEmail = email.Replace("\\", "\\\\").Replace("\"", "\\\"");
            var match = await FindUserAsync(pool, $"email = \"{escapedEmail}\"", user =>
                user.UserStatus == UserStatusType.CONFIRMED &&
                Attribute(user, "sub") != sub &&
                string.Equals(Attribute(user, "email"), email, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Attribute(user, "email_verified"), "true", StringComparison.OrdinalIgnoreCase),
                deadline.Token);
            return new GoogleSignIn(email, match is not null);
        }
        // "Could not check" and "nothing to check" both stop the sign-in, but a misconfigured AWS account or
        // region should be visible in the logs, not silent.
        catch (AmazonCognitoIdentityProviderException ex)
        {
            logger.LogWarning(ex, "Could not query Cognito for Google account collision (pool {Pool}): {ErrorCode}",
                pool, ex.ErrorCode);
            throw;
        }
    }

    /// <summary>The first user of the pool that passes <paramref name="filter"/> (Cognito) and <paramref name="matches"/>.</summary>
    private async Task<UserType?> FindUserAsync(string pool, string filter, Func<UserType, bool> matches,
        CancellationToken ct, int? limit = null)
    {
        string? next = null;
        do
        {
            var request = new ListUsersRequest { UserPoolId = pool, Filter = filter, PaginationToken = next };
            if (limit is { } max) request.Limit = max;
            var response = await Client.ListUsersAsync(request, ct);
            var found = response.Users.FirstOrDefault(matches);
            if (found is not null) return found;
            next = response.PaginationToken;
        } while (!string.IsNullOrEmpty(next));
        return null;
    }

    private string RequirePool() =>
        config[UserPoolSetting] is { Length: > 0 } pool
            ? pool
            : throw new InvalidOperationException($"{UserPoolSetting} is not configured.");

    private static string? Attribute(UserType user, string name) =>
        user.Attributes.FirstOrDefault(attribute => attribute.Name == name)?.Value;
}
