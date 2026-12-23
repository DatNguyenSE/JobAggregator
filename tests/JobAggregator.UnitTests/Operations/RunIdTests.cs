using JobAggregator.Presentation;

namespace JobAggregator.UnitTests.Operations;

/// <summary>The RunId put on every worker log line; it must never make the handler fail.</summary>
public class RunIdTests
{
    [Theory]
    [InlineData("""{"RunId":"7d3c2a1e-0000-4000-8000-000000000001","RawDataKey":"k"}""", "7d3c2a1e-0000-4000-8000-000000000001")]
    [InlineData("""{"Criteria":{"RequestId":"legacy-id"}}""", "legacy-id")]
    [InlineData("""{"RunId":42}""", "42")]
    public void Run_id_is_read_from_current_and_legacy_messages(string body, string expected) =>
        Assert.Equal(expected, Functions.RunIdOf(body));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("\"text\"")]
    [InlineData("""{"Other":1}""")]
    [InlineData("""{"Criteria":"not an object"}""")]
    [InlineData("""{"RunId":""")]
    public void Anything_else_gives_no_run_id(string? body) => Assert.Null(Functions.RunIdOf(body));
}
