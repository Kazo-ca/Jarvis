using Android.App;
using Android.Content;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;

namespace Kazo.Jarvis.Mobile.Notifications;

/// <summary>
/// The notifications of the phone on Android (ADR 0030, sections 2, 4 and 6): two channels the user sets apart, the
/// interaction requests (high importance) and the announcements. A "Sensitive" request carries "Approve" and "Refuse";
/// a "Critical" one only "Refuse", and is approved in the open app. "Approve" asks to unlock the phone (Android 12 and
/// later). The buttons reach <see cref="NoticeActionReceiver"/>, which hands the answer back here. Every step is
/// logged, for the tests on a real phone.
/// </summary>
public sealed partial class AndroidPhoneNotifications : IPhoneNotifications
{
    /// <summary>The channel of the permanent notification of the kept service.</summary>
    public const string LinkChannel = "jarvis_link";

    /// <summary>The channel of the interaction requests.</summary>
    public const string RequestsChannel = "jarvis_requests";

    /// <summary>The channel of the announcements.</summary>
    public const string AnnouncementsChannel = "jarvis_announcements";

    /// <summary>The number of every notice; the tag (the identity of the notice) tells them apart.</summary>
    private const int NoticeNumber = 30;

    private static AndroidPhoneNotifications? current;
    private readonly ILogger<AndroidPhoneNotifications> logger;

    /// <summary>Creates the notifications and their channels.</summary>
    /// <param name="logger">Where each notification shown, removed or answered is written.</param>
    public AndroidPhoneNotifications(ILogger<AndroidPhoneNotifications> logger)
    {
        this.logger = logger;
        current = this;
        EnsureChannels(Platform.AppContext);
    }

    /// <inheritdoc />
    public event Action<Guid, bool>? Answered;

    private static Context AppContext => Platform.AppContext;

    private static NotificationManager Manager =>
        (NotificationManager)(AppContext.GetSystemService(Context.NotificationService) ?? throw new InvalidOperationException("No notification service."));

    /// <summary>Creates the channels (and the one of the calls of Jarvis), once; Android keeps the user's settings of each.</summary>
    /// <param name="context">The app.</param>
    public static void EnsureChannels(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)
            || context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
        {
            return;
        }

        manager.CreateNotificationChannel(new NotificationChannel(LinkChannel, NoticeTexts.LinkChannel, NotificationImportance.Low));
        manager.CreateNotificationChannel(new NotificationChannel(RequestsChannel, NoticeTexts.RequestsChannel, NotificationImportance.High));
        manager.CreateNotificationChannel(new NotificationChannel(AnnouncementsChannel, NoticeTexts.AnnouncementsChannel, NotificationImportance.Default));
        IncomingCallNotice.EnsureChannel(context);
    }

    /// <summary>A button of a notification was pressed (<see cref="NoticeActionReceiver"/>).</summary>
    /// <param name="id">The notice.</param>
    /// <param name="approved">"Approve" or "Refuse".</param>
    /// <returns>Whether the app had its notifications to take it; otherwise the answer is lost.</returns>
    internal static bool Deliver(Guid id, bool approved)
    {
        if (current is not { } notifications)
        {
            return false;
        }

        notifications.LogPressed(id, approved, notifications.Answered is not null);
        notifications.Remove(id);
        notifications.Answered?.Invoke(id, approved);
        return true;
    }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default)
    {
        var manager = Manager;
        var available = manager.AreNotificationsEnabled()
            && (!OperatingSystem.IsAndroidVersionAtLeast(26)
                || manager.GetNotificationChannel(RequestsChannel)?.Importance is not NotificationImportance.None);
        LogChecked(available);
        return Task.FromResult(available ? NativeAvailability.Available : NativeAvailability.Unavailable(NativeReasons.PermissionDenied));
    }

    /// <inheritdoc />
    public void Show(PhoneNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var context = AppContext;
        var interaction = notice.Kind == PhoneNoticeKind.Interaction;
        var builder = Builder(context, interaction ? RequestsChannel : AnnouncementsChannel)
            .SetSmallIcon(Icon(context))
            .SetContentTitle(notice.Title)
            .SetContentText(notice.Text)
            .SetStyle(new Notification.BigTextStyle().BigText(notice.Critical ? notice.Text + "\n" + NoticeTexts.OpenToApprove : notice.Text))
            .SetContentIntent(OpenApp(context, notice.Id))
            .SetAutoCancel(!interaction)
            .SetOnlyAlertOnce(true)
            .SetCategory(interaction ? Notification.CategoryReminder : Notification.CategoryStatus);
        if (interaction)
        {
            // ADR 0030, section 4: a critical request is approved in the open app only; refusing is always allowed.
            if (!notice.Critical)
            {
                builder.AddAction(Button(context, notice.Id, approved: true));
            }

            builder.AddAction(Button(context, notice.Id, approved: false));
        }
        else
        {
            builder.AddAction(new Notification.Action.Builder(
                Android.Graphics.Drawables.Icon.CreateWithResource(context, Icon(context)), NoticeTexts.OpenConversation, OpenApp(context, notice.Id)).Build());
        }

        Manager.Notify(notice.Id.ToString("N"), NoticeNumber, builder.Build());
        LogShown(notice.Id, notice.Kind, notice.Critical);
    }

    /// <inheritdoc />
    public void Remove(Guid id)
    {
        Manager.Cancel(id.ToString("N"), NoticeNumber);
        LogRemoved(id);
    }

    /// <summary>A notification builder on <paramref name="channel"/>, before or after Android 8.</summary>
    /// <param name="context">The app.</param>
    /// <param name="channel">The channel.</param>
    /// <returns>The builder.</returns>
    internal static Notification.Builder Builder(Context context, string channel) =>
        OperatingSystem.IsAndroidVersionAtLeast(26)
            ? new Notification.Builder(context, channel)
#pragma warning disable CA1422 // Before Android 8 there is no channel.
            : new Notification.Builder(context);
#pragma warning restore CA1422

    /// <summary>The icon of the app, for the status bar.</summary>
    /// <param name="context">The app.</param>
    /// <returns>Its resource.</returns>
    internal static int Icon(Context context) => context.ApplicationInfo?.Icon ?? Android.Resource.Drawable.SymDefAppIcon;

    /// <summary>Opens the app where it was, on the request it shows (ADR 0030, section 4).</summary>
    /// <param name="context">The app.</param>
    /// <param name="id">The notice, to tell the intents apart.</param>
    /// <returns>The intent.</returns>
    internal static PendingIntent OpenApp(Context context, Guid id)
    {
        var intent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty) ?? new Intent();
        intent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.NewTask);
        return PendingIntent.GetActivity(context, RequestCode(id, 0), intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)
            ?? throw new InvalidOperationException("No intent to open the app.");
    }

    private static Notification.Action Button(Context context, Guid id, bool approved)
    {
        var intent = new Intent(context, typeof(NoticeActionReceiver))
            .SetAction(NoticeActionReceiver.Action)
            .PutExtra(NoticeActionReceiver.IdExtra, id.ToString())
            .PutExtra(NoticeActionReceiver.ApprovedExtra, approved);
        var pending = PendingIntent.GetBroadcast(context, RequestCode(id, approved ? 1 : 2), intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)
            ?? throw new InvalidOperationException("No intent for the button.");
        var action = new Notification.Action.Builder(
            Android.Graphics.Drawables.Icon.CreateWithResource(context, Icon(context)), approved ? NoticeTexts.Approve : NoticeTexts.Refuse, pending);

        // Provisional (ADR 0030, section 4): a locked phone may refuse, but approving asks to unlock it.
        if (approved && OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            action.SetAuthenticationRequired(true);
        }

        return action.Build();
    }

    private static int RequestCode(Guid id, int button) => HashCode.Combine(id, button);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notifications: {Id} shown ({Kind}, critical: {Critical})")]
    private partial void LogShown(Guid id, PhoneNoticeKind kind, bool critical);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notifications: {Id} removed")]
    private partial void LogRemoved(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notifications: {Id} answered from the notification (approved: {Approved}); the link listens: {Listening}")]
    private partial void LogPressed(Guid id, bool approved, bool listening);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notifications: allowed by the user: {Available}")]
    private partial void LogChecked(bool available);
}
