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
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<Kazo.Jarvis.Kernel.Messages.Conversation.CallStateChanged>, PhoneLinkDesk>(Desk));

        // The voice of the phones (ADR 0029): their microphones and outputs for the voice slices.
        services.TryAddSingleton<PhoneVoiceDesk>();
        services.TryAddSingleton<Kazo.Jarvis.Kernel.Audio.IDeviceAudio>(Voice);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<Kazo.Jarvis.Kernel.Messages.Assistant.TurnStarted>, PhoneVoiceDesk>(Voice));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<AssistantStateChanged>, PhoneVoiceDesk>(Voice));

        // The notifications of the phones (ADR 0030): the open request and the announcements, once the PC is idle.
        services.TryAddSingleton<PhoneNoticeDesk>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<Kazo.Jarvis.Kernel.Messages.Assistant.TurnStarted>, PhoneNoticeDesk>(Notices));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<AnnouncementToSay>, PhoneNoticeDesk>(Notices));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<Kazo.Jarvis.Kernel.Messages.Permissions.ConfirmationOnPhoneRequested>, PhoneNoticeDesk>(Notices));
        return services;
    }

    private static PhoneLinkDesk Desk(IServiceProvider services) => services.GetRequiredService<PhoneLinkDesk>();

    private static PhoneNoticeDesk Notices(IServiceProvider services) => services.GetRequiredService<PhoneNoticeDesk>();

    private static PhoneVoiceDesk Voice(IServiceProvider services) => services.GetRequiredService<PhoneVoiceDesk>();
}
