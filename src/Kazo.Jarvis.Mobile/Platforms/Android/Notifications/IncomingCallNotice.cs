using Android.App;
using Android.Content;
using Android.Media;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.Voice;

namespace Kazo.Jarvis.Mobile.Notifications;

/// <summary>
/// The ringing screen of a call of Jarvis (ADR 0032, section 10): a full-screen notification on its own channel, with
/// the call ringtone repeated until it is answered or stopped. From Android 12 it is a <c>CallStyle</c> incoming call
/// ("Decline", "Accept"); before, a notification with the same two buttons. "Accept" opens the app (on the lock screen
/// too), "Decline" reaches <see cref="CallActionReceiver"/>.
/// </summary>
internal static class IncomingCallNotice
{
    /// <summary>The channel of the calls of Jarvis.</summary>
    public const string Channel = "jarvis_calls";

    /// <summary>The number of the ringing notifications; the tag (the identity of the call) tells them apart.</summary>
    private const int Number = 31;

    /// <summary>A safety: the PC stops the ringing after 30 s, so a notification left behind goes after 40 s.</summary>
    private const long TimeoutMilliseconds = 40_000;

    /// <summary>Creates the channel, once; Android keeps the user's settings.</summary>
    /// <param name="context">The app.</param>
    public static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)
            || context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
        {
            return;
        }

        var channel = new NotificationChannel(Channel, NoticeTexts.CallsChannel, NotificationImportance.High);
        var sound = new AudioAttributes.Builder()
            .SetUsage(AudioUsageKind.NotificationRingtone)!
            .SetContentType(AudioContentType.Sonification)!
            .Build();
        channel.SetSound(RingtoneManager.GetDefaultUri(RingtoneType.Ringtone), sound);
        channel.EnableVibration(true);
        channel.LockscreenVisibility = NotificationVisibility.Public;
        manager.CreateNotificationChannel(channel);
    }

    /// <summary>Rings for <paramref name="ring"/>.</summary>
    /// <param name="context">The app.</param>
    /// <param name="ring">The call from the PC.</param>
    public static void Show(Context context, PhoneRing ring)
    {
        EnsureChannel(context);
        var open = Open(context, ring.Id, MainActivity.ShowCallAction);
        var answer = Open(context, ring.Id, MainActivity.AnswerCallAction);
        var decline = CallActionReceiver.Decline(context, ring.Id);
        var builder = AndroidPhoneNotifications.Builder(context, Channel)
            .SetSmallIcon(AndroidPhoneNotifications.Icon(context))
            .SetContentTitle(NoticeTexts.Calling)
            .SetContentText(ring.Title)
            .SetCategory(Notification.CategoryCall)
            .SetOngoing(true)
            .SetVisibility(NotificationVisibility.Public)
            .SetContentIntent(open)
            .SetFullScreenIntent(open, true);
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            builder.SetTimeoutAfter(TimeoutMilliseconds);
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            var jarvis = new Person.Builder().SetName(NoticeTexts.Title)!.SetImportant(true)!.Build();
            builder.SetStyle(Notification.CallStyle.ForIncomingCall(jarvis, decline, answer));
        }
        else
        {
            builder.AddAction(new Notification.Action.Builder(
                Android.Graphics.Drawables.Icon.CreateWithResource(context, AndroidPhoneNotifications.Icon(context)), NoticeTexts.Decline, decline).Build());
            builder.AddAction(new Notification.Action.Builder(
                Android.Graphics.Drawables.Icon.CreateWithResource(context, AndroidPhoneNotifications.Icon(context)), NoticeTexts.Accept, answer).Build());
        }

        var notification = builder.Build();

        // The ringtone of the channel goes on until the notification is answered or removed.
        notification.Flags |= NotificationFlags.Insistent;
        Manager(context)?.Notify(ring.Id.ToString("N"), Number, notification);
        JarvisCalls.LogRingShown(JarvisCalls.Logger, ring.Id);
    }

    /// <summary>Stops the ringing of <paramref name="ring"/>; nothing when it does not ring.</summary>
    /// <param name="context">The app.</param>
    /// <param name="ring">The identity of the call.</param>
    public static void Cancel(Context context, Guid ring) => Manager(context)?.Cancel(ring.ToString("N"), Number);

    private static NotificationManager? Manager(Context context) =>
        context.GetSystemService(Context.NotificationService) as NotificationManager;

    private static PendingIntent Open(Context context, Guid ring, string action)
    {
        var intent = new Intent(context, typeof(MainActivity))
            .SetAction(action)
            .PutExtra(JarvisCalls.RingExtra, ring.ToString())
            .SetFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
        return PendingIntent.GetActivity(context, HashCode.Combine(ring, action), intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)
            ?? throw new InvalidOperationException("No intent to open the call.");
    }
}
