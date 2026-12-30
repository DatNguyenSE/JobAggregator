using System.Text.Json;

namespace JobAggregator.Presentation.Logging;

/// <summary>
/// Writes each log entry as one JSON line with the fields the Lambda functions' logs have: level, message and the
/// named values of the message template (RunId, ...). One CloudWatch Logs Insights query then reads the logs of
/// both the functions and the Fargate worker. Writing is synchronous on purpose: the worker exits right after its
/// run, so nothing may be left in a buffer.
/// </summary>
internal sealed class JsonLineLoggerProvider(TextWriter output) : ILoggerProvider
{
    private readonly object _gate = new();

    public ILogger CreateLogger(string categoryName) => new JsonLineLogger(this, categoryName);

    public void Dispose()
    {
        // The writer belongs to the caller.
    }

    /// <summary>The level names used by the Lambda JSON log format.</summary>
    internal static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO",
        LogLevel.Warning => "WARN",
        LogLevel.Error => "ERROR",
        _ => "FATAL"
    };

    /// <summary>One entry as JSON. Shared with <see cref="ProcessingWorker"/>, which writes its own start and end lines.</summary>
    internal void Write(string level, string message, IEnumerable<KeyValuePair<string, object?>>? values = null,
        Exception? error = null)
    {
        var entry = new Dictionary<string, object?> { ["level"] = level, ["message"] = message };
        foreach (var (name, value) in values ?? [])
        {
            // The template itself is not a value; anything that is not plain data is written as text.
            if (name == "{OriginalFormat}") continue;
            entry[name] = value is null or string or bool or int or long or double or decimal or Guid ? value : value.ToString();
        }
        if (error is not null)
        {
            entry["errorType"] = error.GetType().FullName;
            entry["errorMessage"] = error.Message;
            entry["stackTrace"] = error.ToString();
        }

        var line = JsonSerializer.Serialize(entry);
        lock (_gate) output.WriteLine(line);
    }

    private sealed class JsonLineLogger(JsonLineLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var values = new List<KeyValuePair<string, object?>> { new("category", category) };
            if (state is IEnumerable<KeyValuePair<string, object?>> named) values.AddRange(named);
            provider.Write(LevelName(logLevel), formatter(state, exception), values, exception);
        }
    }
}
