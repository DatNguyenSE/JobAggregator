using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;
using Amazon.Runtime;
using JobAggregator.Application.Abstractions;

namespace JobAggregator.Infrastructure.Ai;

/// <summary>
/// Amazon Nova Lite through the Bedrock Converse API, with temperature 0. A Bedrock error becomes a
/// <see cref="LanguageModelRequestException"/> that keeps Bedrock's error code, so the use cases can tell a quota
/// from a permission problem without knowing the AWS SDK.
/// </summary>
public sealed class BedrockLanguageModel(IAmazonBedrockRuntime bedrock) : ILanguageModel
{
    /// <summary>
    /// The APAC cross-Region inference profile of Amazon Nova Lite, not a plain model id: Bedrock routes each
    /// request to one of the APAC Regions that serve the model.
    /// </summary>
    internal const string ModelId = "apac.amazon.nova-lite-v1:0";

    public async Task<LanguageModelAnswer> GenerateAsync(string instruction, string text, int maxTokens,
        IReadOnlyList<byte[]>? jpegImages = null)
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

            ConverseResponse response;
            try
            {
                response = await bedrock.ConverseAsync(new ConverseRequest
                {
                    // The analyzer of this SDK version only knows the pattern of plain model ids and ARNs; Converse
                    // also accepts an inference profile id.
#pragma warning disable BedrockRuntime1002
                    ModelId = ModelId,
#pragma warning restore BedrockRuntime1002
                    System = [new SystemContentBlock { Text = instruction }],
                    Messages = [new Message { Role = ConversationRole.User, Content = content }],
                    InferenceConfig = new InferenceConfiguration { MaxTokens = maxTokens, Temperature = 0 }
                });
            }
            catch (AmazonServiceException error)
            {
                throw new LanguageModelRequestException(error.ErrorCode, error);
            }

            if (response.StopReason?.Value != "end_turn")
            {
                throw new LanguageModelIncompleteException(response.StopReason?.Value);
            }
            var blocks = response.Output?.Message?.Content
                ?? throw new InvalidOperationException("Bedrock returned no conversation output.");
            return new LanguageModelAnswer(string.Concat(blocks.Select(block => block.Text)).Trim(),
                response.Usage?.InputTokens ?? 0, response.Usage?.OutputTokens ?? 0);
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
