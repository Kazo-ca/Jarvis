using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kazo.Jarvis.Features.Mobile.Link;

/// <summary>Registration of the PC side of the phone link (ADR 0028, section 3).</summary>
public static class PhoneLinkSlice
{
    /// <summary>Adds the desk the hub of the phone link talks to.</summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddPhoneLinkSlice(this IServiceCollection services)
    {
        services.TryAddSingleton<PhoneLinkDesk>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<AssistantStateChanged>, PhoneLinkDesk>(Desk));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<TurnAnswered>, PhoneLinkDesk>(Desk));
        return services;
    }

    private static PhoneLinkDesk Desk(IServiceProvider services) => services.GetRequiredService<PhoneLinkDesk>();
}
