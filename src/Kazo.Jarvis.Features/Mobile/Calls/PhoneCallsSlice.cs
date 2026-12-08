using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kazo.Jarvis.Features.Mobile.Calls;

/// <summary>Registration of the calls from Jarvis to the phones (ADR 0032).</summary>
public static class PhoneCallsSlice
{
    /// <summary>Adds the call desk, which the hub of the phone link carries to the phones.</summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddPhoneCallsSlice(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<PhoneRingDesk>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<PhoneNoticeSent>, PhoneRingDesk>(Desk));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<CallStateChanged>, PhoneRingDesk>(Desk));
        return services;
    }

    private static PhoneRingDesk Desk(IServiceProvider services) => services.GetRequiredService<PhoneRingDesk>();
}
