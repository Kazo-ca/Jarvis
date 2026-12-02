using Kazo.Jarvis.Kernel.Desktop;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>Simulated <see cref="IOrbWindow"/>: the Web host shows the orb in its page, visible or not.</summary>
public sealed class SimulatedOrbWindow : IOrbWindow, IOrbDock
{
    private volatile bool visible = true;

    /// <inheritdoc />
    public bool IsVisible => visible;

    /// <inheritdoc />
    public event EventHandler? VisibilityChanged;

    /// <inheritdoc />
    public void Show() => Set(true);

    /// <inheritdoc />
    public void Hide() => Set(false);

    /// <inheritdoc />
    public void ToggleVisibility() => Set(!visible);

    private void Set(bool value)
    {
        if (visible == value)
        {
            return;
        }

        visible = value;
        VisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    private int holds;

    /// <inheritdoc />
    public bool Held => Volatile.Read(ref holds) > 0;

    /// <inheritdoc />
    public IDisposable Hold()
    {
        if (Interlocked.Increment(ref holds) == 1)
        {
            // The page hides its orb while a view shows it: it draws again on this event.
            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        }

        return new Release(this);
    }

    private sealed class Release(SimulatedOrbWindow owner) : IDisposable
    {
        private int done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref done, 1) == 0 && Interlocked.Decrement(ref owner.holds) == 0)
            {
                owner.VisibilityChanged?.Invoke(owner, EventArgs.Empty);
            }
        }
    }
}
