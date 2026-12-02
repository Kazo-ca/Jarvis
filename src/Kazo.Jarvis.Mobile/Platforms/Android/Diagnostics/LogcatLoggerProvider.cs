using Android.Util;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.Diagnostics;

/// <summary>
/// Writes what the app logs to Android's own log (logcat) under the tag <see cref="Tag"/>, in Debug and in Release:
/// <c>adb logcat -s Jarvis</c> then shows the phone live during a test, with what Android itself says around it.
/// </summary>
public sealed class LogcatLoggerProvider : ILoggerProvider
{
    /// <summary>The tag of every line.</summary>
    public const string Tag = "Jarvis";

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new LogcatLogger(categoryName[(categoryName.LastIndexOf('.') + 1)..]);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class LogcatLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var priority = logLevel switch
            {
                LogLevel.Trace => LogPriority.Verbose,
                LogLevel.Debug => LogPriority.Debug,
                LogLevel.Information => LogPriority.Info,
                LogLevel.Warning => LogPriority.Warn,
                _ => LogPriority.Error,
            };

            // The same masking as the journal: a token never reaches logcat, which other tools of the phone can read.
            var text = UI.Mobile.Diagnostics.PhoneJournal.Mask($"{category}: {formatter(state, exception)}");
            global::Android.Util.Log.WriteLine(priority, Tag, exception is null ? text : text + "\n" + exception);
        }
    }
}
