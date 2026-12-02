using Android.App;
using Android.Content;
using Android.Util;

namespace Kazo.Jarvis.Mobile.Notifications;

/// <summary>
/// Receives "Approve" and "Refuse" pressed in the notification of a request (ADR 0030, section 4) and hands them to
/// <see cref="AndroidPhoneNotifications"/>, whose link sends them to the PC. Not exported: only the notifications of
/// this app reach it.
/// </summary>
[BroadcastReceiver(Name = "ca.kazo.jarvis.NoticeActionReceiver", Exported = false)]
public sealed class NoticeActionReceiver : BroadcastReceiver
{
    /// <summary>The action of the intents of the buttons.</summary>
    public const string Action = "ca.kazo.jarvis.NOTICE_ANSWER";

    /// <summary>The identity of the notice.</summary>
    public const string IdExtra = "id";

    /// <summary>Whether "Approve" was pressed.</summary>
    public const string ApprovedExtra = "approved";

    private const string Tag = "Jarvis.Notices";

    /// <inheritdoc />
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != Action || !Guid.TryParse(intent.GetStringExtra(IdExtra), out var id))
        {
            Log.Warn(Tag, "A notification button came without its request.");
            return;
        }

        var approved = intent.GetBooleanExtra(ApprovedExtra, false);

        // The kept service keeps the app alive, so its notifications are there; after Android killed the app they are
        // not, and the answer is lost: the request stays open on the PC and in the app.
        if (!AndroidPhoneNotifications.Deliver(id, approved))
        {
            Log.Warn(Tag, $"The answer to {id} (approved: {approved}) arrived while the app was not running; it is lost.");
        }
    }
}
