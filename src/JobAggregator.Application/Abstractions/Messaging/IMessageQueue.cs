namespace JobAggregator.Application.Abstractions;

/// <summary>Sends a message to one of the scrape queues (SQS on AWS).</summary>
public interface IMessageQueue
{
    /// <summary>Sends <paramref name="body"/> to the queue at <paramref name="queueUrl"/>. Fails if the queue does not accept it.</summary>
    Task SendAsync(string queueUrl, string body, CancellationToken cancellationToken = default);
}
