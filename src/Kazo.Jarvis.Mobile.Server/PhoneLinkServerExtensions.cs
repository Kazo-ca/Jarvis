using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>Registration and mapping of the phone link hub (ADR 0028, section 3).</summary>
public static class PhoneLinkServerExtensions
{
    /// <summary>Adds SignalR, the broadcast to the phones and the way to one phone (ADR 0029). The host gives <see cref="IPairedPhones"/>.</summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddJarvisPhoneLinkServer(this IServiceCollection services)
    {
        // A phone streams its microphone in an invocation that lasts the whole listening: a tap or a text must still
        // get through meanwhile (ADR 0029, section 8).
        services.AddSignalR().AddHubOptions<PhoneLinkHub>(options => options.MaximumParallelInvocationsPerClient = 4);
        services.AddSingleton<PhoneConnections>();
        services.AddSingleton<PhoneVoiceChannel>();
        services.AddSingleton<Kazo.Jarvis.Features.Mobile.Link.IPhoneVoiceChannel>(provider => provider.GetRequiredService<PhoneVoiceChannel>());
        services.AddSingleton<IHostedService, PhoneLinkBroadcast>();
        return services;
    }

    /// <summary>Maps the hub on <see cref="PhoneLinkContract.HubPath"/>.</summary>
    /// <param name="endpoints">The host's endpoints.</param>
    /// <returns>The hub's endpoint, for more conventions.</returns>
    public static HubEndpointConventionBuilder MapJarvisPhoneLink(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapHub<PhoneLinkHub>(PhoneLinkContract.HubPath);
}
