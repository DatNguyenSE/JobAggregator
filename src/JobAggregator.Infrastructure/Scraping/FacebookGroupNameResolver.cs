using JobAggregator.Application.Abstractions;
using JobAggregator.Application.Scraping;
using JobAggregator.Infrastructure.Networking;

namespace JobAggregator.Infrastructure.Scraping;

/// <summary>Reads the name of a public Facebook group from the title of its page (<see cref="GroupNameResolver.ParseTitle"/>).</summary>
public sealed class FacebookGroupNameResolver : IGroupNameResolver
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(Ipv6Egress.CreateHandler(allowAutoRedirect: true)) { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("facebookexternalhit/1.1");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi-VN,vi;q=0.9");
        return client;
    }

    public async Task<string?> ResolveAsync(string canonicalUrl, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Http.GetAsync(canonicalUrl, HttpCompletionOption.ResponseContentRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            var html = await response.Content.ReadAsStringAsync(cancellationToken);
            return GroupNameResolver.ParseTitle(html);
        }
        catch (Exception)
        {
            // By contract this never throws: the name is a nicety, and the run that asked for it is already saved.
            // No network, a timeout or a blocked request simply leaves the group unnamed until the next run.
            return null;
        }
    }
}
