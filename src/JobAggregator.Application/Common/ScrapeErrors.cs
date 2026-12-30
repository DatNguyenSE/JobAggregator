namespace JobAggregator.Application.Common;

// Errors the caller can act on. Each message is written for the user (Vietnamese) and the API returns it as is.
// Anything else that escapes a service is a fault: the API logs it and answers 500 without the exception text.

/// <summary>The caller may not do this: plan, quota or ownership. The API answers 403.</summary>
public sealed class ScrapeAccessException(string message) : Exception(message);

/// <summary>The request itself is wrong. The API answers 400.</summary>
public sealed class ScrapeValidationException(string message) : ArgumentException(message);

/// <summary>The request is valid but cannot run in the current state, for example while another run is active. The API answers 409.</summary>
public sealed class ScrapeConflictException(string message) : InvalidOperationException(message);
