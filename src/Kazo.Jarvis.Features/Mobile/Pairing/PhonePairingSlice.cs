using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kazo.Jarvis.Features.Mobile.Pairing;

/// <summary>Registration of the pairing of the phones (US4.1 to US4.3; ADR 0028, section 3).</summary>
public static class PhonePairingSlice
{
    /// <summary>Key of the phones page in the settings window.</summary>
    public const string PageKey = "Mobile.Phones";

    /// <summary>
    /// Adds the paired phones (the <see cref="IPairedPhones"/> the hub asks), the pairing by one-time code and the
    /// « Phones » page. The server itself is a native service of the host (<see cref="IPhoneServer"/>).
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddPhonePairingSlice(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<PhoneRegistry>();
        services.TryAddSingleton<IPairedPhones>(provider => provider.GetRequiredService<PhoneRegistry>());
        services.TryAddSingleton<PhonePairing>();

        // Last of the pages: the phones come after everything the PC does alone.
        if (!services.Any(known => known.ImplementationInstance is SettingsPage { Key: PageKey }))
        {
            services.AddSingleton(new SettingsPage(PageKey, typeof(PhonesSettingsPage), typeof(PhonesSettingsPage), "Title", Order: 90));
        }

        return services;
    }
}
