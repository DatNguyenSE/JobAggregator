using JobAggregator.Application.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace JobAggregator.Presentation.Http;

/// <summary>The error body of the API. <paramref name="Code"/> is stable; <paramref name="Message"/> is written for the user.</summary>
internal sealed record ApiError(string Code, string Message);

/// <summary>
/// Every error the API returns on purpose has the same shape, <c>{ "code": "...", "message": "..." }</c>.
/// The Angular app shows the message only for the codes it knows (core/errors/app-error.ts) and its own text for
/// the rest, so a new code must be added there too. Errors on single form fields use ASP.NET's validation
/// problem format instead (an "errors" object keyed by field).
/// </summary>
internal static class ApiErrors
{
    public const string Validation = "validation_error";
    public const string VersionConflict = "version_conflict";
    public const string ScrapeInvalid = "scrape_invalid";
    public const string ScrapeConflict = "scrape_conflict";
    public const string ScrapeAccessDenied = "scrape_access_denied";
    public const string AccountSuspended = "account_suspended";
    public const string InternalError = "internal_error";

    private const string InternalErrorMessage = "Máy chủ đang gặp lỗi. Vui lòng thử lại sau.";
    private const string BadRequestMessage = "Yêu cầu không hợp lệ. Vui lòng kiểm tra lại.";

    public static IResult Problem(int statusCode, string code, string message) =>
        Results.Json(new ApiError(code, message), statusCode: statusCode);

    /// <summary>400: the request as a whole is wrong (no single field to point at).</summary>
    public static IResult Invalid(string message) => Problem(StatusCodes.Status400BadRequest, Validation, message);

    /// <summary>409: the row changed since the client read it (optimistic concurrency).</summary>
    public static IResult Stale(string message) => Problem(StatusCodes.Status409Conflict, VersionConflict, message);

    /// <summary>
    /// Answers an exception no endpoint handled with a JSON body instead of an empty 500. The exception text never
    /// reaches the client; ASP.NET logs the exception itself.
    /// </summary>
    public static IApplicationBuilder UseApiExceptionHandler(this IApplicationBuilder app) =>
        app.UseExceptionHandler(handler => handler.Run(async context =>
        {
            var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            // A body that cannot be read or bound (malformed JSON, wrong type) is the client's mistake.
            var (status, body) = error is BadHttpRequestException badRequest
                ? (badRequest.StatusCode, new ApiError(Validation, BadRequestMessage))
                : (StatusCodes.Status500InternalServerError, new ApiError(InternalError, InternalErrorMessage));
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(body, context.RequestAborted);
        }));
}

/// <summary>
/// Turns the errors a scrape service raises on purpose into responses, so the job endpoints stay free of
/// try/catch blocks: wrong criteria (400), no access (403), not possible right now (409).
/// </summary>
internal sealed class ScrapeErrorFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ScrapeValidationException error)
        {
            return ApiErrors.Problem(StatusCodes.Status400BadRequest, ApiErrors.ScrapeInvalid, error.Message);
        }
        catch (ScrapeAccessException error)
        {
            return ApiErrors.Problem(StatusCodes.Status403Forbidden, ApiErrors.ScrapeAccessDenied, error.Message);
        }
        catch (ScrapeConflictException error)
        {
            return ApiErrors.Problem(StatusCodes.Status409Conflict, ApiErrors.ScrapeConflict, error.Message);
        }
    }
}
