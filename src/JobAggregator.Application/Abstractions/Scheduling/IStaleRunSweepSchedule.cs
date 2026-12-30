namespace JobAggregator.Application.Abstractions;

/// <summary>The one shared schedule that runs the stale-run sweep.</summary>
public interface IStaleRunSweepSchedule
{
    /// <summary>Moves the shared sweep to an hour after <paramref name="now"/> (UTC).</summary>
    Task PushBackAsync(DateTime now, CancellationToken cancellationToken = default);
}
