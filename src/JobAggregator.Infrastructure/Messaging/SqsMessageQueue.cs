using Amazon.SQS;
using JobAggregator.Application.Abstractions;

namespace JobAggregator.Infrastructure.Messaging;

/// <summary>
/// The scrape queues on Amazon SQS. Each message carries the current trace (<see cref="QueueTrace"/>), so the step
/// that receives it continues the same trace.
/// </summary>
public sealed class SqsMessageQueue(IAmazonSQS sqs) : IMessageQueue
{
    public Task SendAsync(string queueUrl, string body, CancellationToken cancellationToken = default) =>
        sqs.SendMessageAsync(QueueTrace.Message(queueUrl, body), cancellationToken);
}
