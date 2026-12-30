using JobAggregator.Application;
using JobAggregator.Infrastructure;
using JobAggregator.Presentation.Configuration;
using JobAggregator.Presentation.Telemetry;
using Microsoft.Extensions.Logging;

namespace JobAggregator.Presentation;

/// <summary>
/// The dependency container of the queue and schedule functions, which do not run ASP.NET Core.
/// Logs go to the Lambda logger by default, so the level and the named values of a message ({RunId}) become
/// fields of the function's JSON log; the Fargate worker passes its own provider instead. With telemetry on,
/// the same entries are also sent over OTLP.
/// </summary>
internal static class LambdaServices
{
    /// <summary>
    /// The environment variables and the secrets they name. A process that builds more than one container, or
    /// starts telemetry, builds this once and passes it on, so each secret is read once.
    /// </summary>
    public static IConfiguration BuildConfiguration() =>
        new ConfigurationBuilder().AddEnvironmentVariables().AddRuntimeSecrets().Build();

    /// <summary>Services of a function that uses the database.</summary>
    public static ServiceProvider Create(Action<IServiceCollection>? configure = null, Action<ILoggingBuilder>? logging = null,
        IConfiguration? configuration = null, ProcessTelemetry? telemetry = null)
    {
        configuration ??= BuildConfiguration();
        var services = NewCollection(configuration, logging, telemetry);
        services.AddInfrastructure(configuration);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    /// <summary>Services for a function that must not reach the database: no data access is registered at all.</summary>
    public static ServiceProvider CreateFetchOnly(Action<ILoggingBuilder>? logging = null,
        IConfiguration? configuration = null, ProcessTelemetry? telemetry = null)
    {
        var services = NewCollection(configuration ?? BuildConfiguration(), logging, telemetry);
        services.AddApplicationFetchServices();
        services.AddFetchInfrastructure();
        return services.BuildServiceProvider();
    }

    private static ServiceCollection NewCollection(IConfiguration configuration, Action<ILoggingBuilder>? logging,
        ProcessTelemetry? telemetry)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            // Entity Framework logs every SQL command at Information; only its warnings and errors are kept.
            builder.AddFilter("Microsoft", LogLevel.Warning);
            if (logging is not null) logging(builder);
            else builder.AddLambdaLogger(new LambdaLoggerOptions { IncludeException = true });
            // The telemetry belongs to the process, not to this container, which only writes to it.
            if (telemetry is not null) builder.AddProvider(telemetry.Logs);
        });
        return services;
    }
}
