using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Windows.Desktop;
using Microsoft.AspNetCore.Components.WebView.Wpf;

namespace Kazo.Jarvis.Windows.Dialogs;

/// <summary>
/// A normal, resizable window showing one slice component (ADR 0003, section 2). It has its own web view
/// but the provider shared by every window, so a change made here is seen by the others at once.
/// A request with <see cref="DialogRequest.OwnFrame"/> gets a window with no title bar and no system frame,
/// whose page draws the bar (ADR 0031, section 1): it stays a real window, in the taskbar, that maximizes on
/// the work area (the taskbar of Windows stays visible), minimizes, snaps and resizes by its edges.
/// </summary>
internal sealed class DialogWindow : Window
{
    /// <summary>Creates the window for <paramref name="request"/>.</summary>
    /// <param name="services">Provider shared by every window of the host.</param>
    /// <param name="request">The component to show.</param>
    /// <param name="webViewDataFolder">The WebView2 profile folder, the same for every window.</param>
    public DialogWindow(IServiceProvider services, DialogRequest request, string webViewDataFolder)
    {
        Title = request.Title;
        Width = 720;
        Height = 560;
        MinWidth = 360;
        MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (request.Maximized)
        {
            WindowState = WindowState.Maximized;
        }

        var webView = new BlazorWebView
        {
            HostPage = @"wwwroot\index.html",
            Services = services,
        };
        webView.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = webViewDataFolder;
        webView.RootComponents.Add(new RootComponent
        {
            Selector = "#app",
            ComponentType = typeof(DialogRoot),
            Parameters = new Dictionary<string, object?>
            {
                [nameof(DialogRoot.Component)] = request.Component,
                [nameof(DialogRoot.Parameters)] = request.Parameters?.ToDictionary(item => item.Key, item => item.Value!),
            },
        });
        Content = webView;
        if (request.OwnFrame)
        {
            UseOwnFrame(webView);
        }
    }

    /// <summary>Starts the system's move of the window: the user pressed the bar drawn by the page.</summary>
    public void BeginMove()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            NativeMethods.BeginCaptionMove(handle);
        }
    }

    private void UseOwnFrame(FrameworkElement page)
    {
        // The system frame stays (SingleBorderWindow), so that the window maximizes on the work area, snaps and
        // animates like any other; WindowChrome only removes what the system draws of it.
        WindowStyle = WindowStyle.SingleBorderWindow;
        Background = new SolidColorBrush(Color.FromRgb(0x05, 0x0B, 0x14));
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = new Thickness(ResizeEdge),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });

        void Fit()
        {
            // The web view is a child window that takes the mouse: a thin edge of the WPF window is left around
            // it, where the mouse resizes the window. Maximized, there is nothing to resize, but the system
            // pushes the frame past the edges of the screen: the same thickness is given back as a border.
            page.Margin = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(ResizeEdge);
            BorderThickness = WindowState == WindowState.Maximized ? MaximizedOverhang() : new Thickness(0);
        }

        StateChanged += (_, _) => Fit();
        Fit();
    }

    private static Thickness MaximizedOverhang()
    {
        var frame = SystemParameters.WindowResizeBorderThickness;
        var padding = SystemParameters.WindowNonClientFrameThickness.Left - frame.Left;
        return new Thickness(frame.Left + padding, frame.Top + padding, frame.Right + padding, frame.Bottom + padding);
    }

    private const double ResizeEdge = 4;
}
