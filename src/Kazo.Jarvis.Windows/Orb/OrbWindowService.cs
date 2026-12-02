using System.Windows;
using System.Windows.Threading;
using Kazo.Jarvis.Adapters.Files;
using Kazo.Jarvis.Features.Assistant.Orb;
using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Windows.Orb;

/// <summary>
/// <see cref="IOrbWindow"/> of the Windows host. The window itself is created by <see cref="Open"/> once the
/// desktop can show it (the session may be locked at start-up); until then <see cref="Show"/> and
/// <see cref="Hide"/> only record what the user wants.
/// </summary>
internal sealed partial class OrbWindowService : IOrbWindow, IOrbDock
{
    private const double ScreenMargin = 24;
    private const int MinimumVisible = 40;

    private readonly IServiceProvider services;
    private readonly Dispatcher dispatcher;
    private readonly ISettingsStore settings;
    private readonly OrbActivation activation;
    private readonly JarvisPaths paths;
    private readonly ILogger<OrbWindowService> logger;
    private OrbWindow? window;
    private volatile bool wanted = true;

    /// <summary>Creates the service. The window is not created yet.</summary>
    public OrbWindowService(
        IServiceProvider services,
        Dispatcher dispatcher,
        ISettingsStore settings,
        OrbActivation activation,
        JarvisPaths paths,
        ILogger<OrbWindowService> logger)
    {
        this.services = services;
        this.dispatcher = dispatcher;
        this.settings = settings;
        this.activation = activation;
        this.paths = paths;
        this.logger = logger;
    }

    /// <inheritdoc />
    public bool IsVisible => wanted;

    /// <inheritdoc />
    public event EventHandler? VisibilityChanged;

    /// <summary>Raised on the UI thread the first time the orb window is drawn after <see cref="Open"/>.</summary>
    public event EventHandler? Rendered;

    /// <summary>Whether the window exists.</summary>
    public bool IsOpen => window is not null;

    /// <summary>Creates the window at its remembered position, and shows it when the user wants it. UI thread.</summary>
    public void Open()
    {
        dispatcher.VerifyAccess();
        if (window is not null)
        {
            return;
        }

        window = new OrbWindow(services, paths.WebView);
        var placement = settings.Read(OrbPlacement.Section);
        if (placement is { ScreenX: { } x, ScreenY: { } y } && IsOnAScreen(x, y))
        {
            window.PlaceAtScreenPosition(x, y);
        }
        else
        {
            // Bottom right corner of the primary work area; the window is created on the primary screen,
            // so device-independent pixels are right here.
            var area = SystemParameters.WorkArea;
            window.Left = area.Right - OrbWindow.Size - ScreenMargin;
            window.Top = area.Bottom - OrbWindow.Size - ScreenMargin;
        }
        window.Clicked += OnClicked;
        window.RightClicked += OnRightClicked;
        window.Moved += OnMoved;
        window.ContentRendered += OnContentRendered;
        if (wanted && holds == 0)
        {
            window.Show();
        }

        var (openedX, openedY) = window.ScreenPosition;
        LogOpened(openedX, openedY);
    }

    /// <summary>The rectangle of the orb window in physical screen pixels, or <see langword="null"/> while it does not exist. UI thread.</summary>
    public (int X, int Y, int Width, int Height)? ScreenBounds
    {
        get
        {
            dispatcher.VerifyAccess();
            return window?.ScreenBounds;
        }
    }

    /// <summary>
    /// Puts the orb back above the fan (ADR 0010, section 5): a click on a panel activates the fan window, which
    /// then passes over the orb in the "always on top" band (spike E11). UI thread.
    /// </summary>
    public void BringToTop()
    {
        dispatcher.VerifyAccess();
        if (wanted && holds == 0)
        {
            window?.BringToTop();
        }
    }

    /// <summary>Closes and forgets the window (it failed, or the application quits). UI thread.</summary>
    public void Close()
    {
        dispatcher.VerifyAccess();
        var closing = window;
        window = null;
        closing?.Close();
    }

    /// <inheritdoc />
    public void Show() => SetWanted(true);

    /// <inheritdoc />
    public void Hide() => SetWanted(false);

    /// <inheritdoc />
    public void ToggleVisibility() => dispatcher.Invoke(() => SetWanted(!wanted));

    private void SetWanted(bool visible) => dispatcher.Invoke(() =>
    {
        var changed = wanted != visible;
        wanted = visible;
        Apply();

        if (changed)
        {
            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        }
    });

    // The floating orb is on the screen when the user wants it and no view holds the orb (ADR 0031, section 3).
    private void Apply()
    {
        if (window is null)
        {
            return;
        }

        if (wanted && holds == 0)
        {
            window.Show();
            window.Topmost = true;
        }
        else
        {
            window.Hide();
        }
    }

    // Only touched on the UI thread.
    private int holds;

    /// <inheritdoc />
    public bool Held => dispatcher.Invoke(() => holds > 0);

    /// <inheritdoc />
    public IDisposable Hold()
    {
        dispatcher.Invoke(() =>
        {
            holds++;
            Apply();
        });
        return new Release(this);
    }

    private sealed class Release(OrbWindowService owner) : IDisposable
    {
        private int done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref done, 1) != 0)
            {
                return;
            }

            // BeginInvoke: a view is disposed while its window closes, on the UI thread or on the thread of its
            // page; neither must wait for the other.
            owner.dispatcher.BeginInvoke(() =>
            {
                owner.holds--;
                owner.Apply();
            });
        }
    }

    private void OnContentRendered(object? sender, EventArgs e)
    {
        if (sender is OrbWindow rendered)
        {
            rendered.ContentRendered -= OnContentRendered;
        }

        Rendered?.Invoke(this, EventArgs.Empty);
    }

    private void OnRightClicked(object? sender, EventArgs e)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await activation.RightClickAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                LogPublishFailed(exception);
            }
        });
    }

    private void OnClicked(object? sender, EventArgs e)
    {
        // The window catches the press to tell a click from a move (the WebView never sees it); what the click
        // does belongs to the orb slice (stage1/6-orb), the same as a click on the component in the Web host.
        _ = Task.Run(async () =>
        {
            try
            {
                await activation.ClickAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                LogPublishFailed(exception);
            }
        });
    }

    private void OnMoved(object? sender, EventArgs e)
    {
        if (window is null)
        {
            return;
        }

        var (x, y) = window.ScreenPosition;
        var placement = new OrbPlacement { ScreenX = x, ScreenY = y };
        _ = Task.Run(async () =>
        {
            try
            {
                var result = await settings.WriteAsync(OrbPlacement.Section, placement).ConfigureAwait(false);
                LogMoved(x, y, result.Outcome);
            }
            catch (Exception exception)
            {
                LogSaveFailed(exception);
            }
        });
    }

    /// <summary>Whether enough of a window at (<paramref name="x"/>, <paramref name="y"/>) lies on a screen to be grabbed.</summary>
    private static bool IsOnAScreen(int x, int y) =>
        System.Windows.Forms.Screen.AllScreens.Any(screen =>
            screen.WorkingArea.Contains(x + MinimumVisible, y + MinimumVisible));

    [LoggerMessage(Level = LogLevel.Information, Message = "Orb window opened at ({X}, {Y}) screen pixels.")]
    private partial void LogOpened(int x, int y);

    [LoggerMessage(Level = LogLevel.Information, Message = "Orb window moved to ({X}, {Y}) screen pixels; position {Outcome}.")]
    private partial void LogMoved(int x, int y, SettingsWriteOutcome outcome);

    [LoggerMessage(Level = LogLevel.Error, Message = "The orb position could not be saved.")]
    private partial void LogSaveFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The orb click could not be published.")]
    private partial void LogPublishFailed(Exception exception);
}
