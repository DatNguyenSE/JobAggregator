namespace JobAggregator.Application.DTOs;

/// <summary>The raw data of one Facebook fetch: the posts read from a group, before any classification.</summary>
public sealed class FacebookPostBatch
{
    /// <summary>Marks stored raw data as a Facebook batch (<see cref="Kind"/>).</summary>
    public const string BatchKind = "facebook-group-posts";

    public string Kind { get; set; } = BatchKind;
    public int? SourceItemCount { get; set; }
    /// <summary>What Apify charged for the run that read these posts, in USD; null when it did not say.</summary>
    public decimal? ApifyCostUsd { get; set; }
    public List<FacebookRawPost> Posts { get; set; } = new();
}

public sealed class FacebookRawPost
{
    public string ExternalId { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string Text { get; set; } = "";
    public string PostedDate { get; set; } = "";
    public List<string> ImageUrls { get; set; } = new();
    /// <summary>
    /// Keys in storage of the prepared JPEG of each image, same order as <see cref="ImageUrls"/>. Empty when the
    /// images were not staged (older raw data, or a download failed); readers then fall back to the URLs.
    /// </summary>
    public List<string> ImageKeys { get; set; } = new();
}
