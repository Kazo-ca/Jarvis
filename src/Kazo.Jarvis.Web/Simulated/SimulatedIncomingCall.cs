using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// The simulated ringing of the phone (ADR 0032, section 10): the call kept in memory and shown by the /mobile page as a
/// test hook, where "Accept" and "Decline" are pressed as on Android's ringing screen.
/// </summary>
public sealed class SimulatedIncomingCall : IIncomingCall
{
    private readonly Lock gate = new();
    private PhoneRing? ringing;

    /// <inheritdoc />
    public event Action<Guid, bool>? Answered;

    /// <summary>Raised when the phone starts or stops ringing.</summary>
    public event Action? Changed;

    /// <summary>The call ringing, or <see langword="null"/>.</summary>
    public PhoneRing? Ringing
    {
        get
        {
            lock (gate)
            {
                return ringing;
            }
        }
    }

    /// <summary>The call accepted last, kept as the call going on.</summary>
    public Guid? Accepted { get; private set; }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

    /// <inheritdoc />
    public void Ring(PhoneRing ring)
    {
        ArgumentNullException.ThrowIfNull(ring);
        lock (gate)
        {
            ringing = ring;
        }

        Changed?.Invoke();
    }

    /// <inheritdoc />
    public void Accept(Guid ring)
    {
        Accepted = ring;
        Stop(ring);
    }

    /// <inheritdoc />
    public void Stop(Guid ring)
    {
        lock (gate)
        {
            if (ringing?.Id == ring)
            {
                ringing = null;
            }
        }

        Changed?.Invoke();
    }

    /// <summary>"Accept" or "Decline" on the ringing screen, as Android would.</summary>
    /// <param name="ring">The call.</param>
    /// <param name="accept">Accept or decline.</param>
    public void Press(Guid ring, bool accept) => Answered?.Invoke(ring, accept);
}
