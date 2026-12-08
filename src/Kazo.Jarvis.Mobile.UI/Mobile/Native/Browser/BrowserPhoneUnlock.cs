using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;

/// <summary>A browser cannot unlock the phone (ADR 0032, section 10): the action waits for the PC or the open app.</summary>
public sealed class BrowserPhoneUnlock : IPhoneUnlock
{
    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(NativeAvailability.Unavailable(NativeReasons.NotSupported));

    /// <inheritdoc />
    public Task<PhoneUnlockResult> UnlockAsync(PhoneConfirmation confirmation, CancellationToken cancellationToken = default) =>
        Task.FromResult(PhoneUnlockResult.Unavailable);
}
