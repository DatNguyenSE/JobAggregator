namespace JobAggregator.Application.Abstractions;

/// <summary>Reads the public name of a Facebook group. Never throws: an unknown name is null.</summary>
public interface IGroupNameResolver
{
    Task<string?> ResolveAsync(string canonicalUrl, CancellationToken cancellationToken = default);
}
