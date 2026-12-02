using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;

/// <summary>
/// Sends what the app logs to <see cref="PhoneJournal"/>. A host that also runs the PC in the same process (the Web
/// test host) keeps only the categories of the phone.
/// </summary>
public sealed class PhoneJournalLoggerProvider : ILoggerProvider
{
    private readonly PhoneJournal journal;
    private readonly LogLevel minimum;
    private readonly string? only;

    /// <summary>Creates the provider.</summary>
    /// <param name="journal">Where the lines go.</param>
    /// <param name="minimum">Lines below this level are dropped.</param>
    /// <param name="only">A category prefix to keep, or <see langword="null"/> for every category.</param>
    public PhoneJournalLoggerProvider(PhoneJournal journal, LogLevel minimum = LogLevel.Information, string? only = null)
    {
        ArgumentNullException.ThrowIfNull(journal);
        this.journal = journal;
        this.minimum = minimum;
        this.only = only;
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) =>
        new JournalLogger(journal, categoryName, only is null || categoryName.StartsWith(only, StringComparison.Ordinal) ? minimum : LogLevel.None);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class JournalLogger(PhoneJournal journal, string category, LogLevel minimum) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minimum;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (IsEnabled(logLevel))
            {
                journal.Add(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
