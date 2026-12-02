using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// The notifications of the phone (ADR 0030, section 6): the approval requests and the announcements of the PC, each in
/// its own channel the user can set. On Android, <c>NotificationManager</c> with "Approve" and "Refuse" in the
/// notification of a request; in a browser none (the page shows the request in its screen); simulated in the Web host.
/// </summary>
public interface IPhoneNotifications
{
    /// <summary>
    /// "Approve" or "Refuse" pressed in a notification (not in the open app). May come from any thread, even when no
    /// screen is shown.
    /// </summary>
    event Action<Guid, bool>? Answered;

    /// <summary>Whether the notifications reach the user: permission given and channels on.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Available, or why not (<see cref="NativeReasons"/>).</returns>
    Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>Shows a notice, or replaces the one with the same identity.</summary>
    /// <param name="notice">The notice from the PC.</param>
    void Show(PhoneNotice notice);

    /// <summary>Removes the notification of a notice; nothing when it is not shown.</summary>
    /// <param name="id">The identity of the notice.</param>
    void Remove(Guid id);
}
