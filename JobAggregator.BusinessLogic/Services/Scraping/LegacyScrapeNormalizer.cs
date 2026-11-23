using System.Text.Json;

namespace JobAggregator.BusinessLogic.Services.Scraping;

// Older stored runs can contain unstructured text instead of a typed source payload.
internal sealed class LegacyScrapeNormalizer(Amazon.BedrockRuntime.IAmazonBedrockRuntime bedrock)
{
    public async Task<string> NormalizeAsync(string rawData, int maxJobs)
    {
        Console.WriteLine("[Bedrock] Bắt đầu phân tích văn bản...");
        
        try 
        {
            var systemPrompt = $"You are an AI that extracts job information from text. Extract a MAXIMUM of {maxJobs} jobs. Return ONLY a JSON array with objects matching exactly this schema: {{ \"Title\": string, \"SalaryInfo\": string, \"Requirements\": string, \"OtherBenefits\": string, \"Location\": string, \"EmployerName\": string, \"ContactPhone\": string, \"SpecificAddress\": string, \"Platform\": string, \"ExternalId\": string, \"SourceUrl\": string, \"PostedDate\": string }}. IMPORTANT INSTRUCTIONS: 1. For 'SpecificAddress', scan the ENTIRE text and extract ALL DETAILED street addresses available (if there are multiple branches, list them ALL separated by semicolons ';'). DO NOT just extract the city if full street addresses exist. 2. For 'PostedDate', extract the exact posting date and format it STRICTLY as ISO 8601 'YYYY-MM-DD' (e.g. '2026-08-28'). 3. Combine 'Mô tả công việc' and 'Yêu cầu' into 'Requirements'. COPY THE EXACT BULLET POINTS. 4. Extract 'Quyền lợi' into 'OtherBenefits'. COPY EXACT BULLET POINTS. 5. IF NO JOBS FOUND, RETURN []. DO NOT HALLUCINATE.";
            
            System.Text.StringBuilder combinedText = new System.Text.StringBuilder();
            try
            {
                using var apifyDoc = JsonDocument.Parse(rawData);
                if (apifyDoc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var element in apifyDoc.RootElement.EnumerateArray())
                    {
                        if (element.TryGetProperty("text", out var textProp))
                        {
                            string url = element.TryGetProperty("url", out var urlProp) ? urlProp.GetString() ?? "" : "";
                            
                            // Bỏ qua các trang danh sách tìm kiếm để tránh nhiễu AI
                            if (url.Contains("tim-kiem") || url.Contains("tags")) continue;

                            string pageText = textProp.GetString() ?? "";
                            // Giới hạn mỗi trang chi tiết khoảng 15,000 ký tự (loại bỏ text rác ở cuối trang)
                            if (pageText.Length > 15000) pageText = pageText.Substring(0, 15000);
                            
                            combinedText.AppendLine($"--- SOURCE URL: {url} ---");
                            combinedText.AppendLine(pageText);
                            combinedText.AppendLine();
                        }
                    }
                }
            }
            catch
            {
                // Fallback nếu không phải mảng JSON hợp lệ
            }

            string text = combinedText.Length > 0 ? combinedText.ToString() : rawData;
            
            // Bound the amount of legacy text sent to the model.
            if (text.Length > 150000) text = text.Substring(0, 150000);


            return await NovaLiteInference.GenerateAsync(bedrock, systemPrompt,
                "Extract jobs from the following text:\n\n" + text, maxTokens: 2000);
        }
        catch (Amazon.Runtime.AmazonServiceException error)
        {
            Console.WriteLine($"[LegacyExtractionFailed] AwsErrorCode={error.ErrorCode}");
            throw;
        }
    }
}
