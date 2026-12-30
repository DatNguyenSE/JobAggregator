using JobAggregator.Application.Abstractions;
using System.Diagnostics;
using Amazon.SQS.Model;
using JobAggregator.Application.Diagnostics;

namespace JobAggregator.Infrastructure.Messaging;

/// <summary>
/// Carries a trace across the two scrape queues. The API, the fetch step and the processing step run in different
/// processes; the sender writes the current trace into the message attributes (the W3C <c>traceparent</c> value)
/// and the receiver continues it (<see cref="ScrapeTelemetry.StartStep"/>), so one run is one trace.
/// </summary>
public static class QueueTrace
{
    public const string TraceParentAttribute = "traceparent";
    public const string TraceStateAttribute = "tracestate";

    /// <summary>
    /// The message to send. When no host collects traces it carries no attribute, exactly as before tracing existed.
    /// </summary>
    public static SendMessageRequest Message(string queueUrl, string body)
    {
        var request = new SendMessageRequest { QueueUrl = queueUrl, MessageBody = body };
        if (!ScrapeTelemetry.Enabled || Activity.Current is not { IdFormat: ActivityIdFormat.W3C, Id: { } traceParent } activity)
            return request;

        var attributes = new Dictionary<string, MessageAttributeValue> { [TraceParentAttribute] = Text(traceParent) };
        if (!string.IsNullOrEmpty(activity.TraceStateString)) attributes[TraceStateAttribute] = Text(activity.TraceStateString);
        request.MessageAttributes = attributes;
        return request;
    }

    private static MessageAttributeValue Text(string value) => new() { DataType = "String", StringValue = value };
}
