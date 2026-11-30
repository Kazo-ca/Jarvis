using Kazo.Jarvis.Mobile.UI.Mobile.Home;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace Kazo.Jarvis.Mobile;

/// <summary>The app: one window holding one BlazorWebView that shows the phone's first screen.</summary>
public sealed class App : Application
{
    /// <inheritdoc />
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var view = new BlazorWebView { HostPage = "wwwroot/index.html" };
        view.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(PhoneHome) });
        return new Window(new ContentPage { Content = view, BackgroundColor = Color.FromArgb("#05070D") });
    }
}
