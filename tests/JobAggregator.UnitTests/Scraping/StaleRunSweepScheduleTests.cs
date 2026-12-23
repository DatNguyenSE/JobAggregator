using Amazon;
using Amazon.Runtime;
using Amazon.Scheduler;
using Amazon.Scheduler.Model;
using JobAggregator.BusinessLogic.Services.Scraping;
namespace JobAggregator.UnitTests.Scraping;
/// <summary>One shared sweep schedule: every new run moves it to an hour after that run.</summary>
public class StaleRunSweepScheduleTests
{
    private static readonly SweepScheduleSettings Settings = new("job-aggregator-prod",
        "arn:aws:lambda:ap-southeast-1:111122223333:function:job-aggregator-prod-stale-run-sweep",
        "arn:aws:iam::111122223333:role/sweep-scheduler");
    private static readonly DateTime OneOClock = new(2026, 12, 24, 13, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void The_sweep_is_set_one_hour_after_the_run() =>
        Assert.Equal("at(2026-12-24T14:00:00)", StaleRunSweepSchedule.Expression(OneOClock + StaleRunSweepSchedule.Delay));

    [Fact]
    public async Task The_first_run_creates_the_schedule()
    {
        var scheduler = new RecordingScheduler(exists: false);
        await new StaleRunSweepSchedule(scheduler, Settings).PushBackAsync(OneOClock);
        var created = Assert.Single(scheduler.Creates);
        Assert.Equal("at(2026-12-24T14:00:00)", created.ScheduleExpression);
        Assert.Equal("UTC", created.ScheduleExpressionTimezone);
        Assert.Equal(Settings.Group, created.GroupName);
        Assert.Equal(StaleRunSweepSchedule.Name, created.Name);
        Assert.Equal(Settings.FunctionArn, created.Target.Arn);
        Assert.Equal(Settings.RoleArn, created.Target.RoleArn);
        Assert.Equal(ActionAfterCompletion.NONE, created.ActionAfterCompletion);
    }

    [Fact]
    public async Task Each_new_run_pushes_the_same_schedule_later()
    {
        var scheduler = new RecordingScheduler(exists: true);
        var schedule = new StaleRunSweepSchedule(scheduler, Settings);
        await schedule.PushBackAsync(OneOClock);
        await schedule.PushBackAsync(OneOClock.AddMinutes(25));
        Assert.Empty(scheduler.Creates);
        Assert.Equal(["at(2026-12-24T14:00:00)", "at(2026-12-24T14:25:00)"],
            scheduler.Updates.Select(update => update.ScheduleExpression));
        Assert.All(scheduler.Updates, update => Assert.Equal(StaleRunSweepSchedule.Name, update.Name));
    }

    [Fact]
    public async Task Without_settings_nothing_is_scheduled()
    {
        var scheduler = new RecordingScheduler(exists: true);
        await new StaleRunSweepSchedule(scheduler, new SweepScheduleSettings("group", null, "role")).PushBackAsync(OneOClock);
        Assert.Empty(scheduler.Updates);
        Assert.Empty(scheduler.Creates);
    }

    [Fact]
    public void Settings_come_from_the_environment()
    {
        var values = new Dictionary<string, string>
        {
            ["SWEEP_SCHEDULE_GROUP"] = "g", ["SWEEP_FUNCTION_ARN"] = "f", ["SWEEP_SCHEDULER_ROLE_ARN"] = "r",
        };
        var settings = SweepScheduleSettings.From(name => values.GetValueOrDefault(name));
        Assert.True(settings.Configured);
        Assert.False(SweepScheduleSettings.From(_ => null).Configured);
    }

    private sealed class RecordingScheduler(bool exists)
        : AmazonSchedulerClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
    {
        public List<UpdateScheduleRequest> Updates { get; } = [];
        public List<CreateScheduleRequest> Creates { get; } = [];

        public override Task<UpdateScheduleResponse> UpdateScheduleAsync(UpdateScheduleRequest request,
            CancellationToken cancellationToken = default)
        {
            if (!exists) throw new ResourceNotFoundException("Schedule not found");
            Updates.Add(request);
            return Task.FromResult(new UpdateScheduleResponse());
        }

        public override Task<CreateScheduleResponse> CreateScheduleAsync(CreateScheduleRequest request,
            CancellationToken cancellationToken = default)
        {
            Creates.Add(request);
            exists = true;
            return Task.FromResult(new CreateScheduleResponse());
        }
    }
}
