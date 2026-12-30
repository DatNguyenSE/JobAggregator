using System.Diagnostics;
using JobAggregator.Domain.Entities;

namespace JobAggregator.Application.Diagnostics;

/// <summary>
/// The spans of the scrape pipeline: one per step of a run, with the run's outcome on the processing step. Only
/// the .NET diagnostics types are used, so this project depends on no telemetry library: a host that wants the
/// spans subscribes to <see cref="Name"/> (the API project does, with OpenTelemetry, when an OTLP endpoint is
/// configured). Without a subscriber every call here does nothing.
/// <para>
/// There are no counters on purpose. A run is processed by a process that ends right after it (a Fargate task,
/// a short-lived function instance), and a counter that such a process reports starts at its final value, which
/// a Prometheus-style rate cannot see. The numbers are read from the spans and the log line of each run instead.
/// </para>
/// </summary>
public static class ScrapeTelemetry
{
    /// <summary>Name of the activity source.</summary>
    public const string Name = "JobAggregator.Scraping";

    /// <summary>The two steps of a run after the API accepted it, and the sweep that closes abandoned runs.</summary>
    public const string FetchStep = "fetch", ProcessStep = "process", SweepStep = "sweep";

    private static readonly ActivitySource Source = new(Name);

    /// <summary>True when a host is collecting the spans of this pipeline.</summary>
    public static bool Enabled => Source.HasListeners();

    /// <summary>The span of the step that is running, when the current activity is one of this pipeline.</summary>
    private static Activity? CurrentStep =>
        Activity.Current is { } activity && activity.Source.Name == Name ? activity : null;

    /// <summary>
    /// Starts the span of one step of a run. With <paramref name="traceParent"/> (the value a queue message
    /// carries, see <c>QueueTrace</c>) the span continues the trace of the step that sent the message;
    /// without it, it continues the current activity, or starts a new trace.
    /// </summary>
    public static Activity? StartStep(string step, string? runId, string? traceParent = null, string? traceState = null)
    {
        // A missing or malformed value leaves the default context, which means "use the current activity".
        ActivityContext.TryParse(traceParent, traceState, isRemote: true, out var parent);
        var activity = Source.StartActivity("scrape." + step, ActivityKind.Consumer, parent);
        activity?.SetTag("scrape.run.id", runId);
        return activity;
    }

    /// <summary>Marks a step as failed, with the error that ended it.</summary>
    public static void Fail(Activity? step, Exception error)
    {
        if (step is null) return;
        step.SetStatus(ActivityStatusCode.Error, error.GetType().Name);
        step.AddException(error);
    }

    /// <summary>Marks the current step as failed, for code that handles the error itself instead of throwing it on.</summary>
    public static void Fail(Exception error) => Fail(CurrentStep, error);

    /// <summary>Names the source on the current step's span as soon as it is known.</summary>
    public static void SetPlatform(string? platform) => CurrentStep?.SetTag("scrape.platform", platform);

    /// <summary>
    /// Writes how the run ended on the current step's span. A run that ended as failed makes the span an error,
    /// so failed runs can be found and counted like any failed operation.
    /// </summary>
    public static void Describe(ScrapeRun run)
    {
        if (CurrentStep is not { } activity) return;
        activity.SetTag("scrape.platform", run.Platform);
        activity.SetTag("scrape.status", run.Status);
        activity.SetTag("scrape.stop_reason", run.StopReason);
        activity.SetTag("scrape.requested", run.RequestedLimit);
        activity.SetTag("scrape.matched", run.InsertedCount + run.UpdatedCount + run.UnchangedCount);
        activity.SetTag("scrape.failed", run.FailedCount);
        if (run.Status == ScrapeRunStatus.Failed) activity.SetStatus(ActivityStatusCode.Error, run.StopReason);
    }
}
