using JobAggregator.Application.Abstractions;
using Amazon;
using Amazon.Runtime;

namespace JobAggregator.Infrastructure.Networking;

/// <summary>How every AWS SDK client of the app is created: one region rule and one credential rule.</summary>
public static class AwsClients
{
    /// <summary>Region of the project's stacks, used when the environment names none (a developer machine).</summary>
    public const string DefaultRegion = "ap-southeast-1";

    /// <summary>
    /// The region the process runs in. Lambda sets AWS_REGION itself and the Fargate task definition passes it,
    /// so the code follows the stack instead of naming a region.
    /// </summary>
    public static RegionEndpoint Region => ResolveRegion(Environment.GetEnvironmentVariable);

    internal static RegionEndpoint ResolveRegion(Func<string, string?> environment)
    {
        var name = environment("AWS_REGION");
        if (string.IsNullOrWhiteSpace(name)) name = environment("AWS_DEFAULT_REGION");
        return RegionEndpoint.GetBySystemName(string.IsNullOrWhiteSpace(name) ? DefaultRegion : name.Trim());
    }

    /// <summary>
    /// Creates a client with the credentials of the environment. On a developer machine that has none, the SDK
    /// throws while it looks for them; the client is then created without credentials so the app still starts and
    /// only the features that call AWS fail, when they are used. On AWS the role always provides credentials.
    /// </summary>
    public static TClient Create<TClient>(Func<TClient> withEnvironmentCredentials,
        Func<AWSCredentials, TClient> withCredentials)
    {
        try
        {
            return withEnvironmentCredentials();
        }
        catch (Exception)
        {
            return withCredentials(new AnonymousAWSCredentials());
        }
    }
}
