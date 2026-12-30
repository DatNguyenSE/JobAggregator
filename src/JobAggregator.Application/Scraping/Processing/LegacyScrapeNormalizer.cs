using System.Text;
using System.Text.Json;
using JobAggregator.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobAggregator.Application.Scraping.Processing;

/// <summary>
/// Older stored runs can contain unstructured page text instead of a typed source payload. The model turns that
/// text into the job array the Vieclam24h workflow reads. New runs never come through here.
/// </summary>
internal sealed class LegacyScrapeNormalizer(ILanguageModel model, ILogger<LegacyScrapeNormalizer>? logger = null)
{
    // Bounds on what is sent to the model: one detail page, then the whole request.
    private const int MaxPageCharacters = 15_000;
    private const int MaxTotalCharacters = 150_000;
    private const int MaxOutputTokens = 2000;

    private readonly ILogger _logger = logger ?? NullLogger<LegacyScrapeNormalizer>.Instance;

    public async Task<string> NormalizeAsync(string rawData, int maxJobs)
    {
        var pages = ReadPages(rawData);
        var text = pages.Length > 0 ? pages : rawData;
        if (text.Length > MaxTotalCharacters) text = text[..MaxTotalCharacters];

        try
        {
            var answer = await model.GenerateAsync(SystemPrompt(maxJobs),
                "Extract jobs from the following text:\n\n" + text, MaxOutputTokens);
            return answer.Text;
        }
        catch (LanguageModelRequestException error)
        {
            _logger.LogError("Legacy extraction failed (AWS error code {AwsErrorCode})", error.ErrorCode);
            throw;
        }
    }

    /// <summary>
    /// The text of each detail page in a crawler result (an array of { url, text }). Empty when the raw data has
    /// another shape; the caller then sends the raw data itself.
    /// </summary>
    private static string ReadPages(string rawData)
    {
        var combined = new StringBuilder();
        try
        {
            using var document = JsonDocument.Parse(rawData);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return "";
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (!element.TryGetProperty("text", out var textProperty)) continue;
                var url = element.TryGetProperty("url", out var urlProperty) ? urlProperty.GetString() ?? "" : "";
                // Search result pages only add noise for the model.
                if (url.Contains("tim-kiem") || url.Contains("tags")) continue;

                var pageText = textProperty.GetString() ?? "";
                // The tail of a detail page is boilerplate.
                if (pageText.Length > MaxPageCharacters) pageText = pageText[..MaxPageCharacters];

                combined.AppendLine($"--- SOURCE URL: {url} ---");
                combined.AppendLine(pageText);
                combined.AppendLine();
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // Not the crawler shape: whatever was read so far is kept.
        }
        return combined.ToString();
    }

    private static string SystemPrompt(int maxJobs) =>
        $"You are an AI that extracts job information from text. Extract a MAXIMUM of {maxJobs} jobs. Return ONLY a JSON array with objects matching exactly this schema: {{ \"Title\": string, \"SalaryInfo\": string, \"Requirements\": string, \"OtherBenefits\": string, \"Location\": string, \"EmployerName\": string, \"ContactPhone\": string, \"SpecificAddress\": string, \"Platform\": string, \"ExternalId\": string, \"SourceUrl\": string, \"PostedDate\": string }}. IMPORTANT INSTRUCTIONS: 1. For 'SpecificAddress', scan the ENTIRE text and extract ALL DETAILED street addresses available (if there are multiple branches, list them ALL separated by semicolons ';'). DO NOT just extract the city if full street addresses exist. 2. For 'PostedDate', extract the exact posting date and format it STRICTLY as ISO 8601 'YYYY-MM-DD' (e.g. '2026-08-28'). 3. Combine 'Mô tả công việc' and 'Yêu cầu' into 'Requirements'. COPY THE EXACT BULLET POINTS. 4. Extract 'Quyền lợi' into 'OtherBenefits'. COPY EXACT BULLET POINTS. 5. IF NO JOBS FOUND, RETURN []. DO NOT HALLUCINATE.";
}
