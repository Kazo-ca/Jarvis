using Android;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Kazo.Jarvis.Mobile.Notifications;

namespace Kazo.Jarvis.Mobile;

/// <summary>
/// The only activity of the app. Opening it starts the kept service that holds the link with the PC (ADR 0030,
/// section 1), and asks once for the notifications on Android 13 and later.
/// </summary>
[Activity(Theme = "@style/Maui.MainTheme.NoActionBar", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public sealed class MainActivity : MauiAppCompatActivity
{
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
    }
}
