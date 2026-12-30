using System.Diagnostics;
using JobAggregator.Application.DTOs;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using JobAggregator.Application.Common;

namespace JobAggregator.Application.Catalog;

/// <summary>
/// The reads of the job catalog that are kept in memory for a short while (HybridCache). Only reads that are the
/// same for every account and may be slightly out of date belong here. Plans, limits, account status, a run's
/// progress and search results are always read from the database.
/// <para>
/// The cache lives in the memory of each process: every Lambda instance keeps its own copy, and the worker that
/// saves new jobs is another process. So an entry can be out of date for as long as it lives, and
/// <see cref="JobsChangedAsync"/> only reaches the process that calls it. Registering a distributed cache
/// (IDistributedCache) would share both the entries and the invalidation without a change here (docs/adr/0010).
/// </para>
/// </summary>
public interface ICatalogCache
{
    /// <summary>The most common occupation labels of a source (<see cref="IJobSearchService.TopOccupationsAsync"/>), cached.</summary>
    /// <exception cref="ScrapeValidationException">The source is unknown. Nothing is cached for it.</exception>
    Task<IReadOnlyList<OccupationCount>> TopOccupationsAsync(string source, int take, bool includeExpired,
        CancellationToken ct = default);

    /// <summary>
    /// Forgets every entry computed from the stored jobs, after this process added jobs or changed their deadlines.
    /// </summary>
    ValueTask JobsChangedAsync(CancellationToken ct = default);
}

/// <inheritdoc cref="ICatalogCache"/>
public sealed class CatalogCache(HybridCache cache, IServiceScopeFactory scopes) : ICatalogCache
{
    /// <summary>Tag of every entry that is computed from the stored jobs.</summary>
    public const string JobsTag = "jobs";

    /// <summary>
    /// How long the occupation labels are kept. The query behind them counts every stored job and runs on each
    /// visit of the Home page, so a burst of visits now costs one query a minute per process. The lifetime is
    /// kept this short because it is also how late the labels of newly saved jobs can appear.
    /// </summary>
    public static readonly TimeSpan OccupationLifetime = TimeSpan.FromMinutes(1);

    private static readonly string[] JobsTags = [JobsTag];

    private static readonly HybridCacheEntryOptions OccupationEntry = new()
    {
        Expiration = OccupationLifetime, LocalCacheExpiration = OccupationLifetime
    };

    /// <summary>The most common occupation labels of a source (<see cref="JobSearchService.TopOccupationsAsync"/>), cached.</summary>
    /// <exception cref="ScrapeValidationException">The source is unknown. Nothing is cached for it.</exception>
    public async Task<IReadOnlyList<OccupationCount>> TopOccupationsAsync(string source, int take, bool includeExpired,
        CancellationToken ct = default)
    {
        // Checked before the cache is touched, so only the three sources can become keys, whatever a client sends.
        var (platform, count) = JobSearchService.OccupationQuery(source, take);
        // One entry per source holds the longest list a request can ask for. The labels are ordered by count and
        // then by name, so a shorter list is exactly the start of it.
        var labels = await cache.GetOrCreateAsync(
            $"occupations:{platform}:{includeExpired}",
            (scopes, platform, includeExpired, caller: Activity.Current),
            static async (state, token) =>
            {
                // One load can serve several waiting requests and outlive the request that started it. So
                // HybridCache runs it outside any request's context, and it reads through a scope of its own
                // instead of that request's DbContext. For tracing, the load is put back under the request that
                // started it; otherwise its query would be a trace of its own that explains no request.
                if (state.caller is not null) Activity.Current = state.caller;
                await using var scope = state.scopes.CreateAsyncScope();
                var rows = await scope.ServiceProvider.GetRequiredService<IJobSearchService>().TopOccupationsAsync(
                    state.platform, JobSearchService.MaxOccupationLabels, state.includeExpired, token);
                return rows.ToArray();
            },
            OccupationEntry, JobsTags, ct);
        return labels.Length <= count ? labels : labels[..count];
    }

    /// <summary>
    /// Forgets every entry computed from the stored jobs, after this process added jobs or changed their deadlines.
    /// </summary>
    public ValueTask JobsChangedAsync(CancellationToken ct = default) => cache.RemoveByTagAsync(JobsTag, ct);
}
