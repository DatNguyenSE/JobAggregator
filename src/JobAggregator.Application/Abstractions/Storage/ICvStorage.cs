namespace JobAggregator.Application.Abstractions;

/// <summary>Where the CV files are kept. The browser uploads straight to it with a signed URL.</summary>
public interface ICvStorage
{
    bool IsConfigured { get; }

    string CreateUploadUrl(string key, DateTime expiresAt);

    /// <summary>The size of a stored file, or null when there is none.</summary>
    Task<long?> SizeAsync(string key, CancellationToken ct);

    /// <summary>The first <paramref name="maxBytes"/> bytes of a stored file.</summary>
    Task<byte[]> ReadAsync(string key, long maxBytes, CancellationToken ct);

    Task DeleteAsync(string key, CancellationToken ct);
}
