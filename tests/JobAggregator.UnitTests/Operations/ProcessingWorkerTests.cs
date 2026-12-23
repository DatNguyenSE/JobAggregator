using System.Text.Json;
using JobAggregator.Presentation;
namespace JobAggregator.UnitTests.Operations;
/// <summary>The Fargate AI Processor reads its SQS message out of the pipe event that Step Functions passes on.</summary>
public class ProcessingWorkerTests
{
    private const string Body = """{"RunId":"7d3c2a1e-0000-4000-8000-000000000001","RawDataKey":"raw-jobs/a.json"}""";

    private static string Record(object body) => JsonSerializer.Serialize(new
    {
        messageId = "m-1",
        body,
        attributes = new { ApproximateReceiveCount = "1", SentTimestamp = "1767225600000" },
    });

    [Fact]
    public void Reads_the_body_and_sent_time_of_the_single_record()
    {
        Assert.True(ProcessingWorker.TryReadMessage("[" + Record(Body) + "]", out var body, out var sentAt));
        Assert.Equal(Body, body);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), sentAt);
    }

    [Fact]
    public void Accepts_a_record_that_is_not_wrapped_in_an_array() =>
        Assert.True(ProcessingWorker.TryReadMessage(Record(Body), out _, out _));

    [Fact]
    public void A_body_the_pipe_already_parsed_becomes_text_again()
    {
        using var parsed = JsonDocument.Parse(Body);
        Assert.True(ProcessingWorker.TryReadMessage(Record(parsed.RootElement), out var body, out _));
        Assert.Equal(Body, body);
        Assert.Equal("7d3c2a1e-0000-4000-8000-000000000001", Functions.RunIdOf(body));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""[]""")]
    [InlineData("""{"messageId":"m-1"}""")]
    [InlineData("""{"body":""}""")]
    public void Rejects_an_event_without_a_message(string? json) =>
        Assert.False(ProcessingWorker.TryReadMessage(json, out _, out _));

    [Fact]
    public void Rejects_a_batch_of_more_than_one_record() =>
        Assert.False(ProcessingWorker.TryReadMessage("[" + Record(Body) + "," + Record(Body) + "]", out _, out _));

    [Fact]
    public async Task Exits_with_an_error_line_when_the_event_is_missing()
    {
        using var output = new StringWriter();
        var code = await ProcessingWorker.RunAsync(_ => null, output);
        Assert.Equal(2, code);
        using var line = JsonDocument.Parse(output.ToString());
        Assert.Equal("ERROR", line.RootElement.GetProperty("level").GetString());
        Assert.Equal("process", line.RootElement.GetProperty("Step").GetString());
    }
}
