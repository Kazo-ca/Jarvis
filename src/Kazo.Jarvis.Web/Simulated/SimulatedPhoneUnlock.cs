using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// The unlock prompt of the phone in the Web host (ADR 0032, section 10): each prompt ends with <see cref="Next"/>,
/// chosen by the test; <see cref="Shown"/> counts the prompts.
/// </summary>
public sealed class SimulatedPhoneUnlock : IPhoneUnlock
{
    private int shown;

    /// <summary>How the next prompts end; unlocked by default.</summary>
    public PhoneUnlockResult Next { get; set; } = PhoneUnlockResult.Unlocked;

    /// <summary>How many prompts were shown.</summary>
    public int Shown => Volatile.Read(ref shown);

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

    /// <inheritdoc />
    public Task<PhoneUnlockResult> UnlockAsync(PhoneConfirmation confirmation, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref shown);
        return Task.FromResult(Next);
    }
}
