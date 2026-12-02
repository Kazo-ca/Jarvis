using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui;

namespace Kazo.Jarvis.Mobile.Notifications;

/// <summary>
/// The kept service (ADR 0030, section 1): a foreground service that holds the link with the paired PC, so the phone
/// gets the requests and the announcements with the screen off. It starts when the app is launched and stays until
/// "Quit" in its permanent notification, which says the state of the link. Its type is <c>specialUse</c>, plus
/// <c>microphone</c> while a call is on this phone so the microphone stays open with the screen off (provisional).
/// Declared in <c>AndroidManifest.xml</c>, which holds the special use's subtype the attribute cannot carry.
/// </summary>
[Register("ca.kazo.jarvis.JarvisLinkService")]
public sealed partial class JarvisLinkService : Service
{
    /// <summary>The action of "Quit".</summary>
    public const string QuitAction = "ca.kazo.jarvis.QUIT";

    private const int NotificationNumber = 1;

    private ILogger logger = NullLogger.Instance;
    private IPcLink? link;
    private IPairedPcStore? store;
    private string? shownText;
    private bool microphone;
    private string pcName = string.Empty;

    /// <summary>Starts the service, or does nothing when it runs.</summary>
    /// <param name="context">The app.</param>
    public static void Start(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var intent = new Intent(context, typeof(JarvisLinkService));
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            context.StartForegroundService(intent);
        }
        else
        {
            context.StartService(intent);
        }
    }

    /// <inheritdoc />
    public override IBinder? OnBind(Intent? intent) => null;

    /// <inheritdoc />
    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == QuitAction)
        {
            _ = QuitAsync();
            return StartCommandResult.NotSticky;
        }

        AndroidPhoneNotifications.EnsureChannels(this);

        // Android stops an app that does not go to the foreground within seconds of the start: first the notification.
        Foreground(NoticeTexts.Connecting, false);
        if (link is null)
        {
            var services = IPlatformApplication.Current?.Services;
            logger = services?.GetService<ILoggerFactory>()?.CreateLogger<JarvisLinkService>() ?? NullLogger<JarvisLinkService>.Instance;
            link = services?.GetService<IPcLink>();
            store = services?.GetService<IPairedPcStore>();
            if (link is null)
            {
                LogNoLink();
                return StartCommandResult.NotSticky;
            }

            LogStarted(flags.HasFlag(StartCommandFlags.Redelivery) || flags.HasFlag(StartCommandFlags.Retry));
            link.Changed += OnLinkChanged;
            _ = StartLinkAsync(link);
        }

        // Provisional (ADR 0030, section 1): after the phone restarts, nothing until the app is opened again.
        return StartCommandResult.Sticky;
    }

    /// <inheritdoc />
    public override void OnDestroy()
    {
        if (link is not null)
        {
            link.Changed -= OnLinkChanged;
        }

        LogStopped();
        base.OnDestroy();
    }

    private async Task StartLinkAsync(IPcLink started)
    {
        try
        {
            await ReadPcNameAsync().ConfigureAwait(false);
            await started.StartAsync().ConfigureAwait(false);
            OnLinkChanged();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogStartFailed(exception);
        }
    }

    private async Task ReadPcNameAsync()
    {
        if (store is not null && await store.ReadAsync().ConfigureAwait(false) is { } pc)
        {
            pcName = pc.Name;
        }
    }

    private void OnLinkChanged()
    {
        if (link is not { } current)
        {
            return;
        }

        if (current.Status == PcLinkStatus.Connecting && string.IsNullOrEmpty(pcName))
        {
            _ = ReadPcNameAsync();
        }

        var text = current.Status switch
        {
            PcLinkStatus.Connected => NoticeTexts.Connected(string.IsNullOrEmpty(pcName) ? "PC" : pcName),
            PcLinkStatus.NotPaired => NoticeTexts.NotPaired,
            PcLinkStatus.Unreachable or PcLinkStatus.Reconnecting => NoticeTexts.Unreachable,
            _ => NoticeTexts.Connecting,
        };
        var onThisPhone = current.Call.OnThisPhone;
        if (text == shownText && onThisPhone == microphone)
        {
            return;
        }

        if (text != shownText)
        {
            LogLinkState(current.Status);
        }

        Foreground(text, onThisPhone);
    }

    // The permanent notification, and the type of the service: the microphone only during a call on this phone.
    private void Foreground(string text, bool withMicrophone)
    {
        var notification = AndroidPhoneNotifications.Builder(this, AndroidPhoneNotifications.LinkChannel)
            .SetSmallIcon(AndroidPhoneNotifications.Icon(this))
            .SetContentTitle(NoticeTexts.Title)
            .SetContentText(text)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetContentIntent(AndroidPhoneNotifications.OpenApp(this, Guid.Empty))
            .AddAction(new Notification.Action.Builder(
                Android.Graphics.Drawables.Icon.CreateWithResource(this, AndroidPhoneNotifications.Icon(this)), NoticeTexts.Quit, QuitIntent()).Build())
            .Build();
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(34))
            {
                var type = withMicrophone ? ForegroundService.TypeSpecialUse | ForegroundService.TypeMicrophone : ForegroundService.TypeSpecialUse;
                StartForeground(NotificationNumber, notification, type);
            }
            else
            {
                StartForeground(NotificationNumber, notification);
            }

            if (withMicrophone != microphone)
            {
                LogMicrophoneType(withMicrophone);
            }

            shownText = text;
            microphone = withMicrophone;
        }
        catch (Java.Lang.Exception exception)
        {
            // Android refuses the microphone type while the app is in the background, or the start itself when too
            // late: the link goes on, the screen off may cut the microphone.
            LogForegroundRefused(exception, withMicrophone);
            if (withMicrophone)
            {
                Foreground(text, false);
            }
        }
    }

    private PendingIntent QuitIntent()
    {
        var intent = new Intent(this, typeof(JarvisLinkService)).SetAction(QuitAction);
        return PendingIntent.GetService(this, 1, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)
            ?? throw new InvalidOperationException("No intent for Quit.");
    }

    // "Quit" (ADR 0030, section 1): the link closes, the notifications go, the app ends.
    private async Task QuitAsync()
    {
        LogQuit();
        try
        {
            if (link is IAsyncDisposable disposable)
            {
                link.Changed -= OnLinkChanged;
                await disposable.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogStartFailed(exception);
        }
        finally
        {
            link = null;
            if (OperatingSystem.IsAndroidVersionAtLeast(24))
            {
                StopForeground(StopForegroundFlags.Remove);
            }

            StopSelf();
            (GetSystemService(NotificationService) as NotificationManager)?.CancelAll();
            Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.FinishAndRemoveTask();
            Android.OS.Process.KillProcess(Android.OS.Process.MyPid());
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Kept service: started (restarted by Android: {Restarted})")]
    private partial void LogStarted(bool restarted);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kept service: no link to the PC in the services of the app")]
    private partial void LogNoLink();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kept service: the link could not start")]
    private partial void LogStartFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Kept service: the link is {Status}")]
    private partial void LogLinkState(PcLinkStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Kept service: microphone type {On}")]
    private partial void LogMicrophoneType(bool on);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kept service: Android refused the foreground (with the microphone: {Microphone})")]
    private partial void LogForegroundRefused(Exception exception, bool microphone);

    [LoggerMessage(Level = LogLevel.Information, Message = "Kept service: Quit")]
    private partial void LogQuit();

    [LoggerMessage(Level = LogLevel.Information, Message = "Kept service: stopped")]
    private partial void LogStopped();
}
