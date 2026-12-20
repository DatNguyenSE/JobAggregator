namespace JobAggregator.BusinessLogic.DTOs;

public sealed class FacebookPostBatch
{
    public string Kind { get; set; } = "facebook-group-posts";
    public int? SourceItemCount { get; set; }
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
