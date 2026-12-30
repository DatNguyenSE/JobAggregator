using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Abstractions;

/// <summary>The CV record of each account (the file itself is in <see cref="ICvStorage"/>).</summary>
public interface ICvRepository
{
    Task<UserCv?> FindAsync(Guid appUserId, CancellationToken ct = default);

    /// <summary>Replaces the account's CV record with this one, at once.</summary>
    Task SaveAsync(UserCv cv, CancellationToken ct = default);
}

/// <summary>The cover-letter template of each account.</summary>
public interface IApplyTemplateRepository
{
    Task<string?> FindBodyAsync(Guid appUserId, CancellationToken ct = default);

    /// <summary>Saves the template, at once.</summary>
    Task SaveAsync(Guid appUserId, string body, DateTime now, CancellationToken ct = default);

    /// <summary>Removes the template, at once.</summary>
    Task DeleteAsync(Guid appUserId, CancellationToken ct = default);
}

/// <summary>The Gmail permission of each account, and the pending OAuth requests that lead to it.</summary>
public interface IGmailConnectionRepository
{
    Task<UserGmailConnection?> FindAsync(Guid appUserId, CancellationToken ct = default);

    Task<UserGmailConnection?> FindForUpdateAsync(Guid appUserId, CancellationToken ct = default);

    void Add(UserGmailConnection connection);

    void Remove(UserGmailConnection connection);

    /// <summary>Marks the connection as needing to be connected again, at once.</summary>
    Task MarkReconnectAsync(Guid appUserId, CancellationToken ct = default);

    /// <summary>Deletes expired OAuth requests and the account's own pending one, at once.</summary>
    Task DeleteStatesAsync(Guid appUserId, DateTime now, CancellationToken ct = default);

    Task<GmailOAuthState?> FindStateForUpdateAsync(string state, CancellationToken ct = default);

    void AddState(GmailOAuthState state);

    void RemoveState(GmailOAuthState state);
}

/// <summary>The application emails an account has sent.</summary>
public interface IApplicationEmailRepository
{
    /// <summary>How many emails the account sent successfully since a moment.</summary>
    Task<int> CountSentSinceAsync(Guid appUserId, DateTime since, CancellationToken ct = default);

    void Add(ApplicationEmail email);
}
