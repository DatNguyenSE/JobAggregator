namespace JobAggregator.Application.Abstractions;

/// <summary>
/// The model that reads job posts (Amazon Nova Lite on Bedrock). It returns the model's text answer; what the
/// answer means is decided by the caller.
/// </summary>
public interface ILanguageModel
{
    /// <param name="instruction">The system prompt.</param>
    /// <param name="text">The user message.</param>
    /// <param name="maxTokens">Most tokens the answer may have.</param>
    /// <param name="jpegImages">Images sent with the message, as JPEG bytes.</param>
    /// <exception cref="LanguageModelIncompleteException">The model stopped before finishing its answer.</exception>
    /// <exception cref="LanguageModelRequestException">The model service refused or failed the request.</exception>
    Task<LanguageModelAnswer> GenerateAsync(string instruction, string text, int maxTokens,
        IReadOnlyList<byte[]>? jpegImages = null);
}

/// <summary>The model's text answer and the tokens it was billed for (zero when the service did not say).</summary>
public sealed record LanguageModelAnswer(string Text, int InputTokens, int OutputTokens);

/// <summary>The model stopped before it finished its answer, for example on its output limit (<c>max_tokens</c>).</summary>
public sealed class LanguageModelIncompleteException(string? stopReason)
    : InvalidOperationException($"The model stopped before completing its answer: {stopReason}.")
{
    public string? StopReason { get; } = stopReason;
}

/// <summary>The model service refused or failed a request. <see cref="ErrorCode"/> is the service's own error code.</summary>
public sealed class LanguageModelRequestException(string? errorCode, Exception innerException)
    : InvalidOperationException($"The model request failed ({errorCode}).", innerException)
{
    public string? ErrorCode { get; } = errorCode;
}
