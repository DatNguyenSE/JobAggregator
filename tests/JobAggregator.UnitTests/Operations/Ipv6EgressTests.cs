using System.Net;
using Amazon.SQS;
using JobAggregator.Infrastructure.Networking;
namespace JobAggregator.UnitTests.Operations;
/// <summary>The VPC functions leave over IPv6 only, so they must try a host's IPv6 addresses first.</summary>
public class Ipv6EgressTests
{
    [Theory]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("false", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_true_turns_it_on(string? value, bool expected) => Assert.Equal(expected, Ipv6Egress.IsOn(value));

    [Fact]
    public void Ipv6_addresses_come_first_in_resolver_order()
    {
        IPAddress[] resolved =
        [
            IPAddress.Parse("13.251.116.214"), IPAddress.Parse("2406:da18::1"), IPAddress.Parse("52.221.68.114"),
            IPAddress.Parse("2406:da18::2"),
        ];
        var ordered = Ipv6Egress.Order(resolved).Select(address => address.ToString());
        Assert.Equal(["2406:da18::1", "2406:da18::2", "13.251.116.214", "52.221.68.114"], ordered);
    }

    [Fact]
    public void Off_outside_the_vpc_leaves_clients_unchanged()
    {
        // The test process has no USE_IPV6_EGRESS, like dev and the functions outside the VPC.
        Assert.False(Ipv6Egress.Enabled);
        var config = Ipv6Egress.Apply(new AmazonSQSConfig(), dualStack: true);
        Assert.False(config.UseDualstackEndpoint);
        Assert.Null(config.HttpClientFactory);
        Assert.Null(Ipv6Egress.CreateHandler(allowAutoRedirect: false).ConnectCallback);
    }
}
