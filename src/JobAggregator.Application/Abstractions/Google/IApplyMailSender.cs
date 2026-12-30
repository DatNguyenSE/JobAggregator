using JobAggregator.Application.ApplyByEmail;

namespace JobAggregator.Application.Abstractions;

/// <summary>Sends one message through the connected Gmail.</summary>
public interface IApplyMailSender
{
    /// <summary>Returns Gmail's message id. Throws <see cref="GoogleGrantRevokedException"/> when the permission is gone.</summary>
    Task<string> SendAsync(string accessToken, ApplyMail mail, CancellationToken ct);
}
