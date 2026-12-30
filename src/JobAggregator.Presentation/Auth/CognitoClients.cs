using Amazon.CognitoIdentityProvider;
using JobAggregator.Infrastructure.Networking;

namespace JobAggregator.Presentation.Auth;

/// <summary>Cognito admin API client; in the VPC it connects over IPv6 (see <see cref="Ipv6Egress"/>).</summary>
internal static class CognitoClients
{
    public static AmazonCognitoIdentityProviderClient Create() =>
        new(Ipv6Egress.Apply(new AmazonCognitoIdentityProviderConfig()));
}
