using Kazo.Jarvis.Features.Shared;
using Kazo.Jarvis.Kernel.Localization;
using Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;
using Kazo.Jarvis.Mobile.UI.Mobile.Pairing;
using Kazo.Jarvis.Mobile.UI.Mobile.Texts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kazo.Jarvis.Mobile.UI;

/// <summary>Registers the phone slices (ADR 0028, section 1).</summary>
public static class MobileUiServiceCollectionExtensions
{
    /// <summary>
    /// Adds the link to the PC and the pairing. They are scoped: one link per phone screen, which is one per browser
    /// circuit in the Web host and the whole app in the MAUI host. The host gives <see cref="IPairedPcStore"/>,
    /// <see cref="IDeviceName"/> and the texts (<c>IStringLocalizer</c>); a host without camera gets <see cref="NoQrScanner"/>.
    /// The native functions of the voice (ADR 0029, section 9) default to the browser's; a host registers its own
    /// before calling this (the MAUI host its Android ones, the Web host its simulated ones).
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddJarvisMobileUi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<BrowserAudio>();
        services.TryAddScoped<IPhoneMicrophone, BrowserMicrophone>();
        services.TryAddScoped<IPhoneSpeaker, BrowserSpeaker>();
        services.TryAddScoped<IPhoneCallAudio, BrowserCallAudio>();
        services.TryAddScoped<IPhoneSettings, MemoryPhoneSettings>();
        services.TryAddScoped<IPhoneNotifications, BrowserNotifications>();
        services.TryAddScoped<IIncomingCall, BrowserIncomingCall>();
        services.TryAddScoped<IPhoneUnlock, BrowserPhoneUnlock>();
        services.TryAddScoped<SignalRPcLink>();
        services.TryAddScoped<IPcLink>(provider => provider.GetRequiredService<SignalRPcLink>());
        services.TryAddScoped<PcPairingClient>();
        services.TryAddSingleton<IQrScanner, NoQrScanner>();

        // The journal of the phone: a host that wants its file and its sharing registers them before (the MAUI host).
        services.TryAddSingleton<PhoneJournal>();
        services.TryAddSingleton<IJournalSharing, NoJournalSharing>();
        services.TryAddScoped<PhoneJournalDoor>();
        return services;
    }

    /// <summary>
    /// Adds the texts of the phone in the language of the device, for a host that has no assistant language of its own
    /// (the MAUI host). The Web host does not call it: its pages follow the language of its simulated PC.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddJarvisMobileTexts(this IServiceCollection services)
    {
        services.TryAddSingleton<IAssistantLanguageReader, DeviceLanguage>();
        services.AddJarvisShared();
        return services;
    }
}
