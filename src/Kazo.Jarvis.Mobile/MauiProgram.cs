using Kazo.Jarvis.Mobile.UI;
using Kazo.Jarvis.Mobile.Native;
using Kazo.Jarvis.Mobile.Voice;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Kazo.Jarvis.Mobile.Notifications;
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
        // the device.
        builder.Services.AddSingleton<IPairedPcStore, SecurePairedPcStore>();
        builder.Services.AddSingleton<IDeviceName, MauiDeviceName>();
        builder.Services.AddSingleton<IQrScanner, GoogleQrScanner>();
        builder.Services.AddJarvisMobileTexts();

        // The native functions of the voice (ADR 0029, section 9), before the defaults of the phone slices.
        builder.Services.AddSingleton<AndroidCallAudio>();
        builder.Services.AddSingleton<IPhoneCallAudio>(provider => provider.GetRequiredService<AndroidCallAudio>());
        builder.Services.AddSingleton<IPhoneMicrophone, AndroidMicrophone>();
        builder.Services.AddSingleton<IPhoneSpeaker, AndroidSpeaker>();
        builder.Services.AddSingleton<IPhoneSettings, AndroidPhoneSettings>();

        // ADR 0030: the notifications, and the link as a singleton that belongs to the kept service, not to the screen:
        // the screen attaches to it and leaves it open.
        builder.Services.AddSingleton<IPhoneNotifications, AndroidPhoneNotifications>();
        builder.Services.AddSingleton<SignalRPcLink>();
        builder.Services.AddSingleton<IPcLink>(provider => provider.GetRequiredService<SignalRPcLink>());
        builder.Services.AddJarvisMobileUi();

        return builder.Build();
    }
}
