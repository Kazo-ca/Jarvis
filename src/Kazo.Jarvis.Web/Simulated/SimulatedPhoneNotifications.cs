using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// The simulated notifications of the phone (ADR 0030, section 6): kept in memory and shown by the /mobile page as test
/// hooks, where "Approve" and "Refuse" are pressed as in the notification of Android.
/// </summary>
public sealed class SimulatedPhoneNotifications : IPhoneNotifications
{
    private readonly Lock gate = new();
    private readonly List<PhoneNotice> shown = [];

    /// <inheritdoc />
    public event Action<Guid, bool>? Answered;

    /// <summary>Raised when a notification is shown or removed.</summary>
    public event Action? Changed;

    /// <summary>The notifications shown, oldest first.</summary>
    public IReadOnlyList<PhoneNotice> Shown
    {
        get
        {
            lock (gate)
            {
                return [.. shown];
            }
        }
    }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

    /// <inheritdoc />
    public void Show(PhoneNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        lock (gate)
        {
            shown.RemoveAll(entry => entry.Id == notice.Id);
            shown.Add(notice);
        }

        Changed?.Invoke();
    }

    /// <inheritdoc />
    public void Remove(Guid id)
    {
        lock (gate)
        {
            shown.RemoveAll(entry => entry.Id == id);
        }

        Changed?.Invoke();
    }

    /// <summary>A button of the notification is pressed; like Android, the notification goes away.</summary>
    /// <param name="id">The notice.</param>
    /// <param name="approved">"Approve" or "Refuse".</param>
    public void Press(Guid id, bool approved)
    {
        Remove(id);
        Answered?.Invoke(id, approved);
    }
}
