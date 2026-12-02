using Kazo.Jarvis.Mobile.UI;
using Kazo.Jarvis.Mobile.Voice;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;

namespace Kazo.Jarvis.Mobile;

/// <summary>Start-up of the Android host (ADR 0028, section 1).</summary>
public static class MauiProgram
{
    /// <summary>
    /// Provisional, until the pairing work item (US4.2): where the phone looks for the PC. The Android emulator reaches
    /// the PC that runs it at 10.0.2.2, so the Web test host (port 5180) answers as a simulated PC.
    /// </summary>
    public const string DefaultAddress = "http://10.0.2.2:5180";

    /// <summary>Provisional, until the pairing work item: the token of the simulated phone of the Web test host.</summary>
    public const string DefaultToken = "simulated-phone-token";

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

        // The phone slices, their texts in the language of the device, and the PC to reach. The link is scoped: one
        // BlazorWebView, so one link for the whole app.
        builder.Services.AddJarvisMobileTexts();

        // The native functions of the voice (ADR 0029, section 9), before the defaults of the phone slices.
        builder.Services.AddSingleton<AndroidCallAudio>();
        builder.Services.AddSingleton<IPhoneCallAudio>(provider => provider.GetRequiredService<AndroidCallAudio>());
        builder.Services.AddSingleton<IPhoneMicrophone, AndroidMicrophone>();
        builder.Services.AddSingleton<IPhoneSpeaker, AndroidSpeaker>();
        builder.Services.AddSingleton<IPhoneSettings, AndroidPhoneSettings>();
        builder.Services.AddJarvisMobileUi();
        builder.Services.AddSingleton(new PcLinkOptions(
            new Uri(Preferences.Default.Get("pc.address", DefaultAddress)),
            Preferences.Default.Get("pc.token", DefaultToken)));

        return builder.Build();
    }
}
