using System.Text.Json;

namespace JobAggregator.BusinessLogic.Services.Scraping;

internal sealed class ScrapeQueueMessage
{
    private static readonly JsonSerializerOptions MessageJson = new() { PropertyNameCaseInsensitive = true };

    public Guid? RunId { get; init; }
    public string? RawDataKey { get; init; }
    public DateTime? ScrapedAt { get; init; }
    // Set on a scraping queue message so the fetch step needs no database: the run's platform and criteria.
    public string? Platform { get; init; }
    public string? CriteriaJson { get; init; }

    // Fields carried by messages published before the queue contract used RunId.
    public LegacyCriteria? Criteria { get; init; }
    public List<string>? SourceResults { get; init; }
    public List<string>? Errors { get; init; }
    public string? RawJsonData { get; init; }
    // How many times the processing step already continued this run after its time budget ran out (ScrapeContinuation).
    public int ContinueCount { get; init; }

    public Guid GetRunId() => RunId ?? Criteria?.RequestId ?? throw new JsonException("Missing scrape run ID.");

    public static ScrapeQueueMessage Read(string message) =>
        JsonSerializer.Deserialize<ScrapeQueueMessage>(message, MessageJson) ?? throw new JsonException("Missing scrape message.");

    internal sealed class LegacyCriteria
    {
        public Guid? RequestId { get; init; }
    }
}
