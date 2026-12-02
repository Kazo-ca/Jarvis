using Kazo.Jarvis.Mobile.UI;
using Kazo.Jarvis.Mobile.Native;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile;

/// <summary>Start-up of the Android host (ADR 0028, section 1).</summary>
public static class MauiProgram
{
    /// <summary>Builds the app.</summary>
    /// <returns>The app.</returns>
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddMauiBlazorWebView();
#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        // The native functions first (ADR 0028, section 5), then the phone slices and their texts in the language of
        // the device. The link is scoped: one BlazorWebView, so one link for the whole app.
        builder.Services.AddSingleton<IPairedPcStore, SecurePairedPcStore>();
        builder.Services.AddSingleton<IDeviceName, MauiDeviceName>();
        builder.Services.AddSingleton<IQrScanner, GoogleQrScanner>();
        builder.Services.AddJarvisMobileTexts();
        builder.Services.AddJarvisMobileUi();

        return builder.Build();
    }
}
