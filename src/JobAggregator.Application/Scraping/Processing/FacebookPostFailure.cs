using System.Text.Json;
using JobAggregator.Application.Abstractions;

namespace JobAggregator.Application.Scraping.Processing;

internal static class FacebookPostFailure
{
    internal static string FromException(Exception error) => error switch
    {
        FacebookMultipleJsonArraysException => "failed:multiple_json_arrays",
        JsonException => "failed:invalid_json",
        LanguageModelIncompleteException { StopReason: "max_tokens" } => "failed:output_limit",
        LanguageModelIncompleteException => "failed:incomplete_response",
        FacebookImageReadException => "failed:image_read",
        LanguageModelRequestException { ErrorCode: "ThrottlingException" or "ServiceQuotaExceededException" } => "failed:bedrock_limit",
        LanguageModelRequestException { ErrorCode: "AccessDeniedException" or "UnrecognizedClientException" } => "failed:bedrock_access",
        LanguageModelRequestException => "failed:bedrock_request",
        _ => "failed"
    };

    internal static bool IsFailure(string outcome) =>
        outcome == "failed" || outcome.StartsWith("failed:", StringComparison.Ordinal);

    internal static string Describe(string outcome) => outcome switch
    {
        "failed:multiple_json_arrays" => "Bedrock trả nhiều mảng JSON trong cùng một phản hồi",
        "failed:invalid_json" => "Bedrock trả JSON sai định dạng",
        "failed:output_limit" => "Bedrock chạm giới hạn đầu ra trước khi trả xong",
        "failed:incomplete_response" => "Bedrock dừng trước khi trả xong kết quả",
        "failed:image_read" => "không tải hoặc đọc được ảnh của bài Facebook",
        "failed:bedrock_limit" => "Bedrock từ chối do giới hạn lượt gọi hoặc hạn mức",
        "failed:bedrock_access" => "Bedrock từ chối quyền truy cập",
        "failed:bedrock_request" => "yêu cầu tới Bedrock thất bại",
        _ => "chưa xác định được nguyên nhân từ lịch sử xử lý"
    };
}
