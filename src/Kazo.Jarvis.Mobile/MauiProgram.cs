using Kazo.Jarvis.Mobile.Diagnostics;
using Kazo.Jarvis.Mobile.UI;
using Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;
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

        // The technical log, in Debug and in Release: the journal of the phone (memory, a file that survives a crash,
        // its screen, and its lines sent to the PC) and logcat (adb logcat -s Jarvis). The app says everything from
        // the debug level; the libraries from the information level, which gives the steps of the SignalR connection.
        var journal = new PhoneJournal(TimeProvider.System, Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "logs"));
        builder.Services.AddSingleton(journal);
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddFilter("Microsoft", LogLevel.Information);
        builder.Logging.AddFilter("System", LogLevel.Information);
        builder.Logging.AddProvider(new PhoneJournalLoggerProvider(journal, LogLevel.Debug));
        builder.Logging.AddProvider(new LogcatLoggerProvider());
        builder.Services.AddSingleton<IJournalSharing, AndroidJournalSharing>();
        CrashNotes.Watch(journal);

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

        // ADR 0032: Jarvis calls the phone; the kept link rings it even when the screen is closed.
        builder.Services.AddSingleton<IIncomingCall, AndroidIncomingCall>();
        builder.Services.AddSingleton<IPhoneUnlock, AndroidPhoneUnlock>();
        builder.Services.AddSingleton<SignalRPcLink>();
        builder.Services.AddSingleton<IPcLink>(provider => provider.GetRequiredService<SignalRPcLink>());
        builder.Services.AddJarvisMobileUi();

        return builder.Build();
    }
}
