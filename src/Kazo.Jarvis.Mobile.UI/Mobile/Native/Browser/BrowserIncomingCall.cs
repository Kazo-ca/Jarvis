using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;

/// <summary>
/// A browser cannot ring (ADR 0032, section 10): the page shows the call as a "Jarvis is calling" card with "Accept" and
/// "Decline", without a ringtone.
/// </summary>
public sealed class BrowserIncomingCall : IIncomingCall
{
#pragma warning disable CS0067 // A browser has no ringing screen outside the page.
    /// <inheritdoc />
    public event Action<Guid, bool>? Answered;
#pragma warning restore CS0067

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(NativeAvailability.Unavailable(NativeReasons.NotSupported));

    /// <inheritdoc />
    public void Ring(PhoneRing ring)
    {
    }

    /// <inheritdoc />
    public void Accept(Guid ring)
    {
    }

    /// <inheritdoc />
    public void Stop(Guid ring)
    {
    }
}
