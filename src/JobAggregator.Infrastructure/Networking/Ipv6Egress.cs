using JobAggregator.Application.Abstractions;
using System.Net;
using System.Net.Sockets;
using Amazon.Runtime;

namespace JobAggregator.Infrastructure.Networking;

/// <summary>
/// Outbound connections of the functions in the VPC (prod). Their subnets have no IPv4 route out of the VPC: AWS
/// services and Google are reached over IPv6 through an egress-only internet gateway, without a NAT (docs/adr/0008).
/// USE_IPV6_EGRESS=true turns on two things: the dual-stack endpoints of SQS and KMS, whose usual names have no IPv6
/// address, and connecting to a host's IPv6 addresses before its IPv4 ones. IPv4 still serves the S3 gateway endpoint
/// and RDS inside the VPC; a public IPv4 address would only time out.
/// </summary>
public static class Ipv6Egress
{
    public const string Variable = "USE_IPV6_EGRESS";
    // An address that never answers must not use up the request: the next address gets its turn after this.
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(5);

    public static bool Enabled { get; } = IsOn(Environment.GetEnvironmentVariable(Variable));

    internal static bool IsOn(string? value) => string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>The egress settings on an AWS SDK client config; dualStack for a service with IPv6 only there.</summary>
    public static T Apply<T>(T config, bool dualStack = false) where T : ClientConfig
    {
        if (!Enabled) return config;
        config.UseDualstackEndpoint = dualStack;
        config.HttpClientFactory = SdkHttpClients.Instance;
        return config;
    }

    /// <summary>Handler for the app's own HTTP clients (Google, Facebook, the Cognito signing keys).</summary>
    public static SocketsHttpHandler CreateHandler(bool allowAutoRedirect) => new()
    {
        AllowAutoRedirect = allowAutoRedirect,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = Enabled ? ConnectAsync : null,
    };

    /// <summary>IPv6 addresses first, each family in the order the resolver returned it.</summary>
    internal static IReadOnlyList<IPAddress> Order(IEnumerable<IPAddress> addresses) =>
        addresses.OrderBy(address => address.AddressFamily == AddressFamily.InterNetworkV6 ? 0 : 1).ToList();

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint;
        Exception? last = null;
        foreach (var address in Order(await Dns.GetHostAddressesAsync(host.Host, cancellationToken)))
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            attempt.CancelAfter(AttemptTimeout);
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, host.Port), attempt.Token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception error) when ((error is SocketException or OperationCanceledException) && !cancellationToken.IsCancellationRequested)
            {
                socket.Dispose();
                last = error;
            }
        }
        throw new HttpRequestException($"No address of {host.Host} accepted a connection.", last);
    }

    /// <summary>HTTP clients of the AWS SDK, with the same redirect and timeout settings as the SDK's own.</summary>
    private sealed class SdkHttpClients : HttpClientFactory
    {
        public static readonly SdkHttpClients Instance = new();

        public override HttpClient CreateHttpClient(IClientConfig clientConfig)
        {
            var client = new HttpClient(CreateHandler(clientConfig.AllowAutoRedirect));
            if (clientConfig.Timeout is { } timeout) client.Timeout = timeout;
            return client;
        }
    }
}
