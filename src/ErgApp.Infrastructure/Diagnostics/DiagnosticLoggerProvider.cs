using Microsoft.Extensions.Logging;

namespace ErgApp.Infrastructure.Diagnostics;

public sealed class DiagnosticLoggerProvider(DiagnosticLog log) : ILoggerProvider
{
    private const string OwnCategoryPrefix = "ErgApp.";

    public ILogger CreateLogger(string categoryName)
    {
        ArgumentNullException.ThrowIfNull(categoryName);
        LogLevel minimum = categoryName.StartsWith(OwnCategoryPrefix, StringComparison.Ordinal) ? LogLevel.Debug : LogLevel.Warning;
        return new DiagnosticLogger(log, categoryName, minimum);
    }

    public void Dispose()
    {
    }

    private sealed class DiagnosticLogger(DiagnosticLog log, string category, LogLevel minimum) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minimum;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (IsEnabled(logLevel))
            {
                log.Write(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
