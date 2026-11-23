using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;

namespace JobAggregator.BusinessLogic.Services;

internal static class NovaLiteInference
{
    internal const string ModelId = "apac.amazon.nova-lite-v1:0";

    public static async Task<string> GenerateAsync(IAmazonBedrockRuntime bedrock, string instruction, string text,
        int maxTokens, IReadOnlyList<byte[]>? jpegImages = null)
    {
        var content = new List<ContentBlock> { new() { Text = text } };
        var streams = new List<MemoryStream>();
        try
        {
            foreach (var image in jpegImages ?? [])
            {
                var bytes = new MemoryStream(image, writable: false);
                streams.Add(bytes);
                content.Add(new ContentBlock
                {
                    Image = new ImageBlock { Format = ImageFormat.Jpeg, Source = new ImageSource { Bytes = bytes } }
                });
            }

            var response = await bedrock.ConverseAsync(new ConverseRequest
            {
                ModelId = ModelId,
                System = [new SystemContentBlock { Text = instruction }],
                Messages = [new Message { Role = ConversationRole.User, Content = content }],
                InferenceConfig = new InferenceConfiguration { MaxTokens = maxTokens, Temperature = 0 }
            });

            if (response.StopReason?.Value != "end_turn")
            {
                throw new NovaLiteIncompleteResponseException(response.StopReason?.Value);
            }

            var blocks = response.Output?.Message?.Content
                ?? throw new InvalidOperationException("Bedrock returned no conversation output.");
            return string.Concat(blocks.Select(block => block.Text)).Trim();
        }
        finally
        {
            foreach (var stream in streams)
            {
                stream.Dispose();
            }
        }
    }
}

internal sealed class NovaLiteIncompleteResponseException(string? stopReason)
    : InvalidOperationException($"Bedrock stopped before completing extraction: {stopReason}.")
{
    public string? StopReason { get; } = stopReason;
}
