using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;

/// <summary>
/// A browser shows no notification of the PC (ADR 0030, section 6): the link lives with the page, and the page shows
/// the open request in its screen.
/// </summary>
public sealed class BrowserNotifications : IPhoneNotifications
{
#pragma warning disable CS0067 // A browser never answers from a notification.
    /// <inheritdoc />
    public event Action<Guid, bool>? Answered;
#pragma warning restore CS0067

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(NativeAvailability.Unavailable(NativeReasons.NotSupported));

    /// <inheritdoc />
    public void Show(PhoneNotice notice)
    {
    }

    /// <inheritdoc />
    public void Remove(Guid id)
    {
    }
}
