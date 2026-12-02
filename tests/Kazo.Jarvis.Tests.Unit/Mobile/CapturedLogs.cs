using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Tests.Unit.Mobile;

/// <summary>Keeps what is logged, so a test can read the log as the person who diagnoses a failed try would.</summary>
internal sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> lines = new();

    /// <summary>The lines so far: level, category and message.</summary>
    public IReadOnlyList<string> Lines => [.. lines];

    /// <summary>All the lines as one text.</summary>
    public string Text => string.Join('\n', lines);

    /// <summary>A factory that writes here.</summary>
    /// <returns>The factory.</returns>
    public ILoggerFactory Factory() => LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Information).AddProvider(this));

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Captured(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Captured(CapturedLogs owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                owner.lines.Enqueue($"{logLevel} {category}: {formatter(state, exception)}");
            }
        }
    }
}
