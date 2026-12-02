using Android.OS;
using Android.Runtime;
using Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;

namespace Kazo.Jarvis.Mobile.Diagnostics;

/// <summary>
/// Writes to the journal what would otherwise leave no trace: the start of the app (version, phone, Android), and
/// any error nobody caught, on the managed side or on the Java side. The file of the journal is written line by line,
/// so the error is still there when the app is opened again after a crash.
/// </summary>
public static class CrashNotes
{
    private const string Category = "App";
    private static int watching;

    /// <summary>Starts noting; calling it again does nothing.</summary>
    /// <param name="journal">The journal of the phone.</param>
    public static void Watch(PhoneJournal journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (Interlocked.Exchange(ref watching, 1) == 1)
        {
            return;
        }

        journal.Add(LogLevel.Information, Category, Start());
        AppDomain.CurrentDomain.UnhandledException += (_, raised) =>
            Note(journal, "An error nobody caught ends the app", raised.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, raised) =>
            Note(journal, "An error in a task nobody waited for", raised.Exception);
        AndroidEnvironment.UnhandledExceptionRaiser += (_, raised) =>
            Note(journal, "An error nobody caught reached Android", raised.Exception);
    }

    private static void Note(PhoneJournal journal, string what, Exception? exception)
    {
        journal.Add(LogLevel.Critical, Category, what + (exception is null ? " (no detail)." : ":\n" + exception), null);
        global::Android.Util.Log.WriteLine(global::Android.Util.LogPriority.Error, LogcatLoggerProvider.Tag, $"{what}: {exception}");
    }

    private static string Start()
    {
        try
        {
            return $"==== Jarvis {AppInfo.Current.VersionString} (build {AppInfo.Current.BuildString}) starts on {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}, Android {Build.VERSION.Release} (API {(int)Build.VERSION.SdkInt}), process {System.Environment.ProcessId}.";
        }
#pragma warning disable CA1031 // The start line never stops the start.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return "==== Jarvis starts (no detail about the phone: " + exception.Message + ").";
        }
    }
}
