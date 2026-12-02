using Kazo.Jarvis.Kernel.Desktop;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// Simulated <see cref="IDialogService"/>: the Web host cannot open windows, so dialogs show as layers over
/// the page (ADR 0003, section 3), drawn by <c>DialogOverlay</c>. One layer per key. It also plays the frame of
/// a window that draws its own bar (<see cref="IWindowFrame"/>, ADR 0031): a minimized layer is hidden, a
/// restored one is smaller, and nothing moves.
/// </summary>
public sealed class OverlayDialogService : IDialogService, IWindowFrame
{
    private readonly Lock gate = new();
    private readonly List<DialogRequest> open = [];
    private readonly HashSet<string> minimized = new(StringComparer.Ordinal);
    private readonly HashSet<string> restored = new(StringComparer.Ordinal);

    /// <summary>Raised after a dialog opened or closed, on any thread.</summary>
    public event EventHandler? Changed;

    /// <inheritdoc />
    public event Action<string>? Closed;

    /// <summary>The open dialogs, oldest first.</summary>
    public IReadOnlyList<DialogRequest> OpenDialogs
    {
        get
        {
            lock (gate)
            {
                return [.. open];
            }
        }
    }

    /// <inheritdoc />
    public void Open(DialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (gate)
        {
            if (open.Any(dialog => dialog.Key == request.Key))
            {
                // Like a window brought forward: a minimized one comes back.
                if (!minimized.Remove(request.Key))
                {
                    return;
                }
            }
            else
            {
                open.Add(request);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        frameChanged?.Invoke(request.Key);
    }

    /// <inheritdoc />
    public void Close(string key)
    {
        int removed;
        lock (gate)
        {
            removed = open.RemoveAll(dialog => dialog.Key == key);
            minimized.Remove(key);
            restored.Remove(key);
        }

        if (removed > 0)
        {
            Closed?.Invoke(key);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public bool IsOpen(string key)
    {
        lock (gate)
        {
            return open.Any(dialog => dialog.Key == key);
        }
    }

    private Action<string>? frameChanged;

    /// <inheritdoc />
    event Action<string>? IWindowFrame.Changed
    {
        add => frameChanged += value;
        remove => frameChanged -= value;
    }

    /// <inheritdoc />
    public bool IsMaximized(string key)
    {
        lock (gate)
        {
            return open.Any(dialog => dialog.Key == key && dialog.Maximized) && !restored.Contains(key);
        }
    }

    /// <inheritdoc />
    public bool IsMinimized(string key)
    {
        lock (gate)
        {
            return minimized.Contains(key);
        }
    }

    /// <inheritdoc />
    public void Minimize(string key)
    {
        lock (gate)
        {
            if (!open.Any(dialog => dialog.Key == key) || !minimized.Add(key))
            {
                return;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        frameChanged?.Invoke(key);
    }

    /// <inheritdoc />
    public void ToggleMaximize(string key)
    {
        lock (gate)
        {
            if (!open.Any(dialog => dialog.Key == key))
            {
                return;
            }

            if (!restored.Add(key))
            {
                restored.Remove(key);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        frameChanged?.Invoke(key);
    }

    /// <summary>A layer of the page does not move.</summary>
    /// <param name="key">The key given when it was opened.</param>
    public void BeginMove(string key)
    {
    }
}
