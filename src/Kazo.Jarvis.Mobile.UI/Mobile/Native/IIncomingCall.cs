using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// A call from Jarvis, as the phone rings it (ADR 0032, sections 2 and 10). On Android, an incoming self-managed call
/// (<c>TelecomManager.addNewIncomingCall</c> on the "Jarvis" account) with a full-screen <c>CallStyle</c> notification
/// and the call ringtone, so the lock screen, the car and a Bluetooth headset can take it; in a browser none (the page
/// shows a "Jarvis is calling" card without a ringtone); simulated in the Web host.
/// </summary>
public interface IIncomingCall
{
    /// <summary>
    /// "Accept" (<see langword="true"/>) or "Decline" pressed outside the app: the full-screen screen, the notification,
    /// the car or a headset. May come from any thread, even when no screen is shown.
    /// </summary>
    event Action<Guid, bool>? Answered;

    /// <summary>Whether the phone can ring in full screen, even locked: permission given, calls allowed.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Available, or why not (<see cref="NativeReasons"/>).</returns>
    Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>Rings for <paramref name="ring"/>; a call already ringing with the same identity is left as it is.</summary>
    /// <param name="ring">The call from the PC.</param>
    void Ring(PhoneRing ring);

    /// <summary>The PC gave the call to this phone: the ringing stops and the call becomes the call going on.</summary>
    /// <param name="ring">The identity of the call.</param>
    void Accept(Guid ring);

    /// <summary>The ringing stops: declined, taken on another phone, or over. Nothing when it does not ring.</summary>
    /// <param name="ring">The identity of the call.</param>
    void Stop(Guid ring);
}
