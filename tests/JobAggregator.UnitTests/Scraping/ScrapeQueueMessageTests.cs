using System.Text.Json;
using JobAggregator.BusinessLogic.Services.Scraping;

namespace JobAggregator.UnitTests.Scraping;

public class ScrapeQueueMessageTests
{
    [Fact]
    public void Reads_the_current_contract_case_insensitively()
    {
        var id = Guid.NewGuid();

        var message = ScrapeQueueMessage.Read($$"""{"runId":"{{id}}","rawDataKey":"raw-jobs/facebook/a.json","continueCount":2}""");

        Assert.Equal(id, message.GetRunId());
        Assert.Equal("raw-jobs/facebook/a.json", message.RawDataKey);
        Assert.Equal(2, message.ContinueCount);
    }

    [Fact]
    public void Reads_the_run_id_of_messages_from_before_the_run_id_contract()
    {
        var id = Guid.NewGuid();

        var message = ScrapeQueueMessage.Read($$$"""{"Criteria":{"RequestId":"{{{id}}}"}}""");

        Assert.Equal(id, message.GetRunId());
        Assert.Equal(0, message.ContinueCount);
    }

    [Fact]
    public void A_message_without_a_run_id_is_rejected() =>
        Assert.Throws<JsonException>(() => ScrapeQueueMessage.Read("""{"RawDataKey":"x"}""").GetRunId());

    [Fact]
    public void A_null_message_is_rejected() => Assert.Throws<JsonException>(() => ScrapeQueueMessage.Read("null"));

    [Fact]
    public void The_continuation_count_survives_a_round_trip()
    {
        var sent = new ScrapeQueueMessage { RunId = Guid.NewGuid(), RawDataKey = "k", ContinueCount = 3 };

        var received = ScrapeQueueMessage.Read(JsonSerializer.Serialize(sent));

        Assert.Equal(sent.RunId, received.RunId);
        Assert.Equal(3, received.ContinueCount);
    }
}
