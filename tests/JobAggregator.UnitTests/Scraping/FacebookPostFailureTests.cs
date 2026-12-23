using System.Text.Json;
using Amazon.Runtime;
using JobAggregator.BusinessLogic.Services;
using JobAggregator.BusinessLogic.Services.Scraping;

namespace JobAggregator.UnitTests.Scraping;

public class FacebookPostFailureTests
{
    public static TheoryData<Exception, string> Errors => new()
    {
        // Derives from JsonException, so the more specific code must win.
        { new FacebookMultipleJsonArraysException(), "failed:multiple_json_arrays" },
        { new JsonException("bad"), "failed:invalid_json" },
        { new NovaLiteIncompleteResponseException("max_tokens"), "failed:output_limit" },
        { new NovaLiteIncompleteResponseException("content_filtered"), "failed:incomplete_response" },
        { new FacebookImageReadException(new HttpRequestException("404")), "failed:image_read" },
        { new AmazonServiceException("slow down") { ErrorCode = "ThrottlingException" }, "failed:bedrock_limit" },
        { new AmazonServiceException("quota") { ErrorCode = "ServiceQuotaExceededException" }, "failed:bedrock_limit" },
        { new AmazonServiceException("denied") { ErrorCode = "AccessDeniedException" }, "failed:bedrock_access" },
        { new AmazonServiceException("other") { ErrorCode = "ValidationException" }, "failed:bedrock_request" },
        { new InvalidOperationException("unknown"), "failed" },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public void Exceptions_map_to_stored_failure_codes(Exception error, string expected)
    {
        var code = FacebookPostFailure.FromException(error);

        Assert.Equal(expected, code);
        Assert.True(FacebookPostFailure.IsFailure(code));
    }

    [Theory]
    [InlineData("inserted")]
    [InlineData("outside_search")]
    [InlineData("failure")]
    public void Other_outcomes_are_not_failures(string outcome) => Assert.False(FacebookPostFailure.IsFailure(outcome));

    [Fact]
    public void Every_known_code_has_a_specific_description()
    {
        var unknown = FacebookPostFailure.Describe("failed:something_new");
        foreach (var code in new[] { "failed:multiple_json_arrays", "failed:invalid_json", "failed:output_limit",
                     "failed:incomplete_response", "failed:image_read", "failed:bedrock_limit", "failed:bedrock_access",
                     "failed:bedrock_request" })
        {
            Assert.NotEqual(unknown, FacebookPostFailure.Describe(code));
        }
    }
}
