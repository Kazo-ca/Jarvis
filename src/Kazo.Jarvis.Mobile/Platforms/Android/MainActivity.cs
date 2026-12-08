using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Kazo.Jarvis.Mobile.Notifications;
using Kazo.Jarvis.Mobile.Voice;

namespace Kazo.Jarvis.Mobile;

/// <summary>
/// The only activity of the app. Opening it starts the kept service that holds the link with the PC (ADR 0030,
/// section 1), and asks once for the notifications on Android 13 and later. The ringing screen of a call of Jarvis opens
/// it too (ADR 0032, section 10): over the lock screen, and "Accept" answers the call.
/// </summary>
[Activity(Theme = "@style/Maui.MainTheme.NoActionBar", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public sealed class MainActivity : MauiAppCompatActivity
{
    /// <summary>The ringing screen was tapped: the app shows the call, over the lock screen.</summary>
    public const string ShowCallAction = "ca.kazo.jarvis.SHOW_CALL";

    /// <summary>"Accept" was pressed on the ringing screen: the app shows the call and answers it.</summary>
    public const string AnswerCallAction = "ca.kazo.jarvis.ANSWER_CALL";

    private const int NotificationsRequest = 30;

    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // ADR 0030, section 6: refused, the requests still show in the open app, and the settings screen says so.
        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
        {
            RequestPermissions([Manifest.Permission.PostNotifications], NotificationsRequest);
        }

        try
        {
            JarvisLinkService.Start(this);
        }
        catch (Java.Lang.Exception exception)
        {
            // The link then lives with the screen, as before the kept service.
            Android.Util.Log.Warn("Jarvis.Service", $"The kept service could not start: {exception.Message}");
        }

        OpenCall(Intent);
    }

    /// <inheritdoc />
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenCall(intent);
    }

    /// <inheritdoc />
    protected override void OnStop()
    {
        // Provisional (ADR 0032): the app shows over the lock screen only for the call that opened it.
        ShowOverLockScreen(false);
        base.OnStop();
    }

    private void OpenCall(Intent? intent)
    {
        if (intent?.Action is not (ShowCallAction or AnswerCallAction))
        {
            return;
        }

        ShowOverLockScreen(true);
        if (intent.Action == AnswerCallAction && Guid.TryParse(intent.GetStringExtra(JarvisCalls.RingExtra), out var ring))
        {
            JarvisCalls.Deliver(ring, accept: true);
        }
    }

    private void ShowOverLockScreen(bool show)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(27))
        {
            SetShowWhenLocked(show);
            SetTurnScreenOn(show);
        }
    }
}
