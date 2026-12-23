using System.Globalization;
using Amazon.Scheduler;
using Amazon.Scheduler.Model;

namespace JobAggregator.BusinessLogic.Services.Scraping;

/// <summary>Where the shared stale-run sweep schedule lives. Any empty value turns scheduling off (local runs).</summary>
public sealed record SweepScheduleSettings(string? Group, string? FunctionArn, string? RoleArn)
{
    public bool Configured => !string.IsNullOrWhiteSpace(Group) && !string.IsNullOrWhiteSpace(FunctionArn) &&
                              !string.IsNullOrWhiteSpace(RoleArn);

    public static SweepScheduleSettings From(Func<string, string?> environment) => new(
        environment("SWEEP_SCHEDULE_GROUP"), environment("SWEEP_FUNCTION_ARN"), environment("SWEEP_SCHEDULER_ROLE_ARN"));
}

public interface IStaleRunSweepSchedule
{
    /// <summary>Moves the shared sweep to <see cref="StaleRunSweepSchedule.Delay"/> after <paramref name="now"/> (UTC).</summary>
    Task PushBackAsync(DateTime now, CancellationToken cancellationToken = default);
}

/// <summary>
/// The stale-run sweep runs from one shared, one-time EventBridge Scheduler schedule. Every new run moves it to an hour
/// later, so the sweep runs an hour after the last run started and never on a day without runs. The sweep moves it again
/// while runs are still active. While new runs keep moving it, <see cref="JobCatalogService.StartAsync"/> closes the
/// stale runs of every owner, so no run waits for the sweep. The schedule stays after it runs (one per stack, free) and is
/// only moved; deleting it after each run could race with the sweep that moves it.
/// </summary>
public sealed class StaleRunSweepSchedule(IAmazonScheduler scheduler, SweepScheduleSettings settings) : IStaleRunSweepSchedule
{
    public const string Name = "stale-run-sweep";
    public static readonly TimeSpan Delay = TimeSpan.FromHours(1);
    private const string Description = "Closes stale scrape runs. Moved an hour later by every new run.";

    public async Task PushBackAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        if (!settings.Configured) return;
        var expression = Expression(now + Delay);
        try
        {
            await scheduler.UpdateScheduleAsync(Update(expression), cancellationToken);
        }
        catch (ResourceNotFoundException)
        {
            try
            {
                await scheduler.CreateScheduleAsync(Create(expression), cancellationToken);
            }
            catch (ConflictException)
            {
                // Another run created it a moment ago: move that one instead.
                await scheduler.UpdateScheduleAsync(Update(expression), cancellationToken);
            }
        }
    }

    /// <summary>One-time expression of a UTC time, for example at(2026-12-24T14:00:00).</summary>
    internal static string Expression(DateTime utc) =>
        "at(" + utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + ")";

    private Target Target() => new()
    {
        Arn = settings.FunctionArn,
        RoleArn = settings.RoleArn,
        Input = "{}",
        RetryPolicy = new RetryPolicy { MaximumRetryAttempts = 2, MaximumEventAgeInSeconds = 3600 },
    };

    private UpdateScheduleRequest Update(string expression) => new()
    {
        GroupName = settings.Group, Name = Name, Description = Description, State = ScheduleState.ENABLED,
        ScheduleExpression = expression, ScheduleExpressionTimezone = "UTC",
        FlexibleTimeWindow = new FlexibleTimeWindow { Mode = FlexibleTimeWindowMode.OFF },
        ActionAfterCompletion = ActionAfterCompletion.NONE, Target = Target(),
    };

    private CreateScheduleRequest Create(string expression) => new()
    {
        GroupName = settings.Group, Name = Name, Description = Description, State = ScheduleState.ENABLED,
        ScheduleExpression = expression, ScheduleExpressionTimezone = "UTC",
        FlexibleTimeWindow = new FlexibleTimeWindow { Mode = FlexibleTimeWindowMode.OFF },
        ActionAfterCompletion = ActionAfterCompletion.NONE, Target = Target(),
    };
}
