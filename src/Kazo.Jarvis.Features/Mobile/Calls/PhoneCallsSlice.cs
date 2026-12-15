using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kazo.Jarvis.Features.Mobile.Calls;

/// <summary>Registration of the calls from Jarvis to the phones (ADR 0032).</summary>
public static class PhoneCallsSlice
{
    /// <summary>
    /// Adds the call desk, which the hub of the phone link carries to the phones, and the call log with its « Appels »
    /// page (section 7).
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddPhoneCallsSlice(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<PhoneRingDesk>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<PhoneNoticeSent>, PhoneRingDesk>(Desk));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<CallStateChanged>, PhoneRingDesk>(Desk));

        services.TryAddSingleton(provider => new PhoneCallLog(
            provider.GetRequiredService<Kazo.Jarvis.Kernel.Storage.IDocumentStore>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<Kazo.Jarvis.Kernel.Permissions.IOpenConfirmations>(),
            () => provider.GetService<IPairedPhones>(),
            provider.GetService<Microsoft.Extensions.Logging.ILogger<PhoneCallLog>>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<CallRingStarted>, PhoneCallLog>(Log));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<CallAnswered>, PhoneCallLog>(Log));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<CallDeclined>, PhoneCallLog>(Log));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<CallMissed>, PhoneCallLog>(Log));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<CallStateChanged>, PhoneCallLog>(Log));
        if (!services.Any(known => known.ImplementationInstance is SettingsPage { Key: PhoneCallOptions.LogPageKey }))
        {
            // Purges the old calls at start-up and every day.
            services.AddHostedService(Log);

            // Right after the « Téléphones » page.
            services.AddSingleton(new SettingsPage(PhoneCallOptions.LogPageKey, typeof(CallLogPage), typeof(CallLogPage), "Title", Order: 91));
        }

        return services;
    }

    private static PhoneRingDesk Desk(IServiceProvider services) => services.GetRequiredService<PhoneRingDesk>();

    private static PhoneCallLog Log(IServiceProvider services) => services.GetRequiredService<PhoneCallLog>();
}
