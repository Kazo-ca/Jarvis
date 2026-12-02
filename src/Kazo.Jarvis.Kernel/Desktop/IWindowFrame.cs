namespace Kazo.Jarvis.Kernel.Desktop;

/// <summary>
/// The commands of a window whose component draws its own bar (<see cref="DialogRequest.OwnFrame"/>, ADR 0031,
/// section 1): the window has no system frame, so the component asks the host to minimize it, to maximize or
/// restore it and to move it. Closing goes through <see cref="IDialogService.Close"/>. Callable from any thread.
/// A host with no window of its own may leave this service out: the component then shows no button.
/// </summary>
public interface IWindowFrame
{
    /// <summary>Raised with its key after a window was maximized, restored or minimized, on any thread.</summary>
    event Action<string>? Changed;

    /// <summary>Whether the window of <paramref name="key"/> is maximized.</summary>
    /// <param name="key">The key given when it was opened.</param>
    /// <returns><see langword="true"/> when it takes the work area of its screen.</returns>
    bool IsMaximized(string key);

    /// <summary>Whether the window of <paramref name="key"/> is minimized.</summary>
    /// <param name="key">The key given when it was opened.</param>
    /// <returns><see langword="true"/> when it is only in the taskbar.</returns>
    bool IsMinimized(string key);

    /// <summary>Minimizes the window of <paramref name="key"/>. Does nothing when none is open.</summary>
    /// <param name="key">The key given when it was opened.</param>
    void Minimize(string key);

    /// <summary>Maximizes the window of <paramref name="key"/>, or restores it when it is maximized.</summary>
    /// <param name="key">The key given when it was opened.</param>
    void ToggleMaximize(string key);

    /// <summary>
    /// Starts moving the window of <paramref name="key"/> with the mouse: called when the user presses the
    /// left button on the bar. The system then follows the mouse until the button is released.
    /// </summary>
    /// <param name="key">The key given when it was opened.</param>
    void BeginMove(string key);
}
