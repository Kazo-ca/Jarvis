using Android.App;
using Android.Content;
using Android.Util;
using Kazo.Jarvis.Mobile.Voice;

namespace Kazo.Jarvis.Mobile.Notifications;

/// <summary>
/// Receives "Decline" pressed on the ringing screen of a call of Jarvis (ADR 0032, section 2) and hands it to
/// <see cref="JarvisCalls"/>, whose link tells the PC. "Accept" opens the app instead (<see cref="MainActivity"/>). Not
/// exported: only the notifications of this app reach it.
/// </summary>
[BroadcastReceiver(Name = "ca.kazo.jarvis.CallActionReceiver", Exported = false)]
public sealed class CallActionReceiver : BroadcastReceiver
{
    /// <summary>The action of the "Decline" intent.</summary>
    public const string DeclineAction = "ca.kazo.jarvis.CALL_DECLINE";

    private const string Tag = "Jarvis.Calls";

    /// <summary>The intent of "Decline" for <paramref name="ring"/>.</summary>
    /// <param name="context">The app.</param>
    /// <param name="ring">The identity of the call.</param>
    /// <returns>The intent.</returns>
    public static PendingIntent Decline(Context context, Guid ring)
    {
        var intent = new Intent(context, typeof(CallActionReceiver))
            .SetAction(DeclineAction)
            .PutExtra(JarvisCalls.RingExtra, ring.ToString());
        return PendingIntent.GetBroadcast(context, HashCode.Combine(ring, DeclineAction), intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)
            ?? throw new InvalidOperationException("No intent for the decline button.");
    }

    /// <inheritdoc />
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != DeclineAction || !Guid.TryParse(intent.GetStringExtra(JarvisCalls.RingExtra), out var ring))
        {
            Log.Warn(Tag, "A decline came without its call.");
            return;
        }

        JarvisCalls.Deliver(ring, accept: false);
    }
}
