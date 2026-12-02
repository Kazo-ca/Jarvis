using System.Windows;
using System.Windows.Threading;
using Kazo.Jarvis.Adapters.Files;
using Kazo.Jarvis.Kernel.Desktop;

namespace Kazo.Jarvis.Windows.Dialogs;

/// <summary>
/// <see cref="IDialogService"/> of the Windows host: one <see cref="DialogWindow"/> per key. It is also the
/// <see cref="IWindowFrame"/> of the windows that draw their own bar (ADR 0031, section 1).
/// </summary>
internal sealed class WindowDialogService : IDialogService, IWindowFrame
{
    private readonly IServiceProvider services;
    private readonly Dispatcher dispatcher;
    private readonly JarvisPaths paths;

    // Only touched on the UI thread.
    private readonly Dictionary<string, DialogWindow> open = new(StringComparer.Ordinal);

    /// <summary>Creates the service.</summary>
    public WindowDialogService(IServiceProvider services, Dispatcher dispatcher, JarvisPaths paths)
    {
        this.services = services;
        this.dispatcher = dispatcher;
        this.paths = paths;
    }

    /// <inheritdoc />
    public event Action<string>? Closed;

    /// <inheritdoc />
    public void Open(DialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        dispatcher.Invoke(() =>
        {
            if (open.TryGetValue(request.Key, out var existing))
            {
                if (existing.WindowState == WindowState.Minimized)
                {
                    // Back to what it was before it was minimized: the projects view comes back maximized.
                    SystemCommands.RestoreWindow(existing);
                }

                existing.Activate();
                return;
            }

            var window = new DialogWindow(services, request, paths.WebView);
            window.Closed += (_, _) =>
            {
                open.Remove(request.Key);
                Closed?.Invoke(request.Key);
            };
            window.StateChanged += (_, _) => frameChanged?.Invoke(request.Key);
            open[request.Key] = window;
            window.Show();
        });
    }

    /// <inheritdoc />
    public void Close(string key) => dispatcher.Invoke(() =>
    {
        if (open.TryGetValue(key, out var window))
        {
            window.Close();
        }
    });

    /// <inheritdoc />
    public bool IsOpen(string key) => dispatcher.Invoke(() => open.ContainsKey(key));

    /// <summary>Closes every dialog (the application quits).</summary>
    public void CloseAll() => dispatcher.Invoke(() =>
    {
        foreach (var window in open.Values.ToList())
        {
            window.Close();
        }
    });

    private Action<string>? frameChanged;

    /// <inheritdoc />
    event Action<string>? IWindowFrame.Changed
    {
        add => frameChanged += value;
        remove => frameChanged -= value;
    }

    /// <inheritdoc />
    public bool IsMaximized(string key) => dispatcher.Invoke(() => open.TryGetValue(key, out var window) && window.WindowState == WindowState.Maximized);

    /// <inheritdoc />
    public bool IsMinimized(string key) => dispatcher.Invoke(() => open.TryGetValue(key, out var window) && window.WindowState == WindowState.Minimized);

    /// <inheritdoc />
    public void Minimize(string key) => dispatcher.Invoke(() =>
    {
        if (open.TryGetValue(key, out var window))
        {
            window.WindowState = WindowState.Minimized;
        }
    });

    /// <inheritdoc />
    public void ToggleMaximize(string key) => dispatcher.Invoke(() =>
    {
        if (open.TryGetValue(key, out var window))
        {
            window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
    });

    /// <inheritdoc />
    public void BeginMove(string key) => dispatcher.BeginInvoke(() =>
    {
        // Not Invoke: the move is a modal loop of the system, which must not hold the thread of the page that asked.
        if (open.TryGetValue(key, out var window))
        {
            window.BeginMove();
        }
    });
}
