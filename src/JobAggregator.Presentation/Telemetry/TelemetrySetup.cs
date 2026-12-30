using System.Diagnostics;
using System.Runtime.CompilerServices;
using JobAggregator.Application.Diagnostics;
using JobAggregator.Infrastructure.Networking;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace JobAggregator.Presentation.Telemetry;

/// <summary>
/// Traces and logs sent over OTLP: traces to Grafana Tempo and logs to Grafana Loki, directly (Grafana Cloud) or
/// through a collector (the local Grafana stack). Nothing here is active until OTEL_EXPORTER_OTLP_ENDPOINT is
/// set, so an environment without it behaves, and logs to CloudWatch, exactly as before.
/// <para>
/// The OpenTelemetry SDK reads its own settings from configuration: the endpoint, OTEL_EXPORTER_OTLP_HEADERS (on
/// AWS it comes from a secret, see RuntimeSecrets), OTEL_SERVICE_NAME, OTEL_RESOURCE_ATTRIBUTES and
/// OTEL_TRACES_SAMPLER.
/// </para>
/// <para>
/// No metrics are exported. Every process here is short-lived (a function instance, a Fargate task per run), and
/// a counter that such a process reports starts at its final value, which a Prometheus-style rate cannot see.
/// Request rates, error rates and durations are read from the spans instead (docs/adr/0009).
/// </para>
/// </summary>
internal static class TelemetrySetup
{
    public const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";
    private const string ProtocolKey = "OTEL_EXPORTER_OTLP_PROTOCOL";
    private const string ServiceNameKey = "OTEL_SERVICE_NAME";

    /// <summary>Longest time an API request on Lambda waits for its spans and logs to be sent.</summary>
    public static readonly TimeSpan RequestFlushTimeout = TimeSpan.FromSeconds(1);

    /// <summary>Longest time a queue step or the Fargate worker waits for the same. Nobody is waiting on those.</summary>
    public static readonly TimeSpan StepFlushTimeout = TimeSpan.FromSeconds(5);

    public static bool IsOn(IConfiguration configuration) => !string.IsNullOrWhiteSpace(configuration[EndpointKey]);

    /// <summary>True in a Lambda function, whose process is frozen between invocations.</summary>
    private static bool OnLambda => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AWS_LAMBDA_FUNCTION_NAME"));

    /// <summary>
    /// Registers tracing and log export, and returns whether it did: without an endpoint nothing is registered.
    /// </summary>
    /// <param name="serviceName">The name telemetry is filed under, unless OTEL_SERVICE_NAME names another.</param>
    /// <param name="webApi">True for the HTTP API, which also traces its requests.</param>
    public static bool AddTelemetry(this IServiceCollection services, IConfiguration configuration, string serviceName, bool webApi)
    {
        if (!IsOn(configuration)) return false;
        Register(services, configuration, serviceName, webApi);
        return true;
    }

    // A method of its own, never inlined: a process without an endpoint then does not even load the OpenTelemetry
    // assemblies, which keeps its cold start as it was.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Register(IServiceCollection services, IConfiguration configuration, string serviceName, bool webApi)
    {
        services.AddSingleton<TelemetryFlusher>();
        // Entity Framework logs every SQL command, and the database spans already show them.
        services.AddLogging(logging =>
            logging.AddFilter<OpenTelemetryLoggerProvider>("Microsoft.EntityFrameworkCore", LogLevel.Warning));
        services.AddOpenTelemetry()
            // No instance id: Loki would turn it into a label, and every function instance would be a new stream.
            .ConfigureResource(resource => resource.AddService(
                string.IsNullOrWhiteSpace(configuration[ServiceNameKey]) ? serviceName : configuration[ServiceNameKey]!,
                autoGenerateServiceInstanceId: false))
            .WithTracing(tracing =>
            {
                tracing.AddSource(ScrapeTelemetry.Name).AddHttpClientInstrumentation().AddNpgsql();
                if (webApi) tracing.AddAspNetCoreInstrumentation();
                tracing.AddOtlpExporter(Exporter);
                // Added after the exporter, so a request's own span is already queued when this sends the queue.
                if (webApi && OnLambda)
                    tracing.AddProcessor(provider => new FlushWhenRequestEnds(provider.GetRequiredService<TelemetryFlusher>()));
            })
            // The message as a reader sees it becomes the log line; its named values stay as attributes.
            .WithLogging(logging => logging.AddOtlpExporter(Exporter), options => options.IncludeFormattedMessage = true);

        void Exporter(OtlpExporterOptions options)
        {
            // The SDK's default is gRPC. The Grafana Cloud gateway and port 4318 of a collector speak OTLP over HTTP.
            if (string.IsNullOrWhiteSpace(configuration[ProtocolKey])) options.Protocol = OtlpExportProtocol.HttpProtobuf;
            // In the VPC only IPv6 leaves, so the exporter connects the same way as every other client (ADR 0008).
            if (!Ipv6Egress.Enabled) return;
            options.HttpClientFactory = () =>
            {
                // Like the exporter's own client: no redirects and no cookies, so the configured headers only ever
                // go to the configured endpoint.
                var handler = Ipv6Egress.CreateHandler(allowAutoRedirect: false);
                handler.UseCookies = false;
                return new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(options.TimeoutMilliseconds) };
            };
        }
    }

    /// <summary>
    /// Lambda freezes the API's process as soon as a request is answered, and the exporters send on background
    /// threads. So what a request produced is sent when its server span ends, which is the last thing ASP.NET Core
    /// does for a request.
    /// </summary>
    private sealed class FlushWhenRequestEnds(TelemetryFlusher flusher) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity activity)
        {
            if (activity is { Kind: ActivityKind.Server, Parent: null }) flusher.Flush(RequestFlushTimeout);
        }
    }
}

/// <summary>
/// Sends the spans and log entries that are still waiting in memory. The exporters send in batches every few
/// seconds on background threads, which is too late in a Lambda function (frozen between invocations) and in a
/// Fargate task that exits after its run.
/// </summary>
internal sealed class TelemetryFlusher(IServiceProvider services)
{
    /// <summary>
    /// After a flush that ran out of time the backend is slow or unreachable. Later flushes are skipped this long,
    /// so that it costs one slow request and not every request.
    /// </summary>
    private static readonly TimeSpan PauseAfterTimeout = TimeSpan.FromSeconds(30);

    private long _pausedUntil;

    /// <summary>
    /// Waits at most <paramref name="timeout"/> for both exporters. Returns false when one of them did not finish:
    /// what it had not sent stays queued and goes out with a later batch.
    /// </summary>
    public bool Flush(TimeSpan timeout)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _pausedUntil)) return false;
        var milliseconds = (int)timeout.TotalMilliseconds;
        // Resolved here and not in the constructor: the tracer provider itself creates the processor that calls this.
        var traces = services.GetService<TracerProvider>();
        var logs = services.GetService<LoggerProvider>();
        // Side by side, so the wait is the slower of the two exports and not their sum.
        var logsFlushed = Task.Run(() => logs?.ForceFlush(milliseconds) ?? true);
        var tracesFlushed = traces?.ForceFlush(milliseconds) ?? true;
        var flushed = logsFlushed.GetAwaiter().GetResult() && tracesFlushed;
        if (!flushed)
            Interlocked.Exchange(ref _pausedUntil, Environment.TickCount64 + (long)PauseAfterTimeout.TotalMilliseconds);
        return flushed;
    }
}

/// <summary>
/// Telemetry of a process that runs no web host: the queue and schedule functions and the Fargate worker. It is
/// built once per process, because the listeners behind it are process-wide; the service containers of that
/// process only add <see cref="Logs"/> to their logging.
/// </summary>
internal sealed class ProcessTelemetry : IDisposable
{
    private readonly ServiceProvider _services;

    private ProcessTelemetry(ServiceProvider services)
    {
        _services = services;
        // No host starts the tracer here: resolving it is what makes it listen.
        services.GetRequiredService<TracerProvider>();
        Logs = services.GetServices<ILoggerProvider>().OfType<OpenTelemetryLoggerProvider>().Single();
    }

    /// <summary>The telemetry of this process, or null when no OTLP endpoint is configured.</summary>
    public static ProcessTelemetry? Start(IConfiguration configuration, string serviceName)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        return services.AddTelemetry(configuration, serviceName, webApi: false)
            ? new ProcessTelemetry(services.BuildServiceProvider())
            : null;
    }

    /// <summary>Sends log entries over OTLP. A container adds it next to its own log output.</summary>
    public ILoggerProvider Logs { get; }

    /// <summary>Sends what is waiting, before the function is frozen. See <see cref="TelemetryFlusher"/>.</summary>
    public void Flush() => _services.GetRequiredService<TelemetryFlusher>().Flush(TelemetrySetup.StepFlushTimeout);

    /// <summary>Sends what is waiting and stops the exporters.</summary>
    public void Dispose() => _services.Dispose();
}
