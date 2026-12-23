using JobAggregator.Presentation.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.UnitTests.Operations;

public class OriginVerificationTests
{
    private const string Secret = "cloudfront-shared-value";

    /// <summary>Runs one request through the middleware; the endpoint behind it answers 204.</summary>
    private static async Task<int> Send(string? configured, string? header, string headerName = OriginVerification.HeaderName)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [OriginVerification.ConfigurationKey] = configured })
            .Build();
        var app = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        app.UseOriginVerification(configuration);
        app.Run(context => { context.Response.StatusCode = StatusCodes.Status204NoContent; return Task.CompletedTask; });
        var context = new DefaultHttpContext();
        if (header is not null) context.Request.Headers[headerName] = header;

        await app.Build()(context);
        return context.Response.StatusCode;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Without_a_configured_value_every_request_passes(string? configured) =>
        Assert.Equal(StatusCodes.Status204NoContent, await Send(configured, header: null));

    [Fact]
    public async Task Request_through_cloudfront_passes() =>
        Assert.Equal(StatusCodes.Status204NoContent, await Send(Secret, Secret));

    [Fact]
    public async Task Header_names_are_case_insensitive() =>
        Assert.Equal(StatusCodes.Status204NoContent, await Send(Secret, Secret, headerName: "x-origin-verify"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("guess")]
    [InlineData("cloudfront-shared")] // prefix of the real value
    [InlineData("cloudfront-shared-value-and-more")]
    [InlineData("CLOUDFRONT-SHARED-VALUE")] // values are case-sensitive
    public async Task Request_that_skips_cloudfront_is_refused(string? header) =>
        Assert.Equal(StatusCodes.Status403Forbidden, await Send(Secret, header));
}
