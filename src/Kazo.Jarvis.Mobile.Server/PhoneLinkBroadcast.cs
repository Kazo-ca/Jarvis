using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>Sends what <see cref="PhoneLinkDesk"/> raises to every connected phone (they are all paired: see <see cref="PhoneLinkHub"/>).</summary>
public sealed class PhoneLinkBroadcast : IHostedService
{
    private readonly PhoneLinkDesk desk;
    private readonly IHubContext<PhoneLinkHub> hub;
    private readonly PhoneConnections connections;

    /// <summary>Creates the broadcast.</summary>
    /// <param name="desk">The PC side of the link.</param>
    /// <param name="hub">The connected phones.</param>
    /// <param name="connections">The connections of each phone, to tell each one how it sees the call.</param>
    public PhoneLinkBroadcast(PhoneLinkDesk desk, IHubContext<PhoneLinkHub> hub, PhoneConnections connections)
    {
        this.desk = desk;
        this.hub = hub;
        this.connections = connections;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        desk.OrbChanged += SendOrbAsync;
        desk.Answered += SendAnswerAsync;
        desk.CallChanged += SendCallAsync;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        desk.OrbChanged -= SendOrbAsync;
        desk.Answered -= SendAnswerAsync;
        desk.CallChanged -= SendCallAsync;
        return Task.CompletedTask;
    }

    private Task SendOrbAsync(PhoneOrbState orb) => hub.Clients.All.SendAsync(PhoneLinkContract.OrbChanged, orb);

    private Task SendAnswerAsync(PhoneExchange exchange) => hub.Clients.All.SendAsync(PhoneLinkContract.Answered, exchange);

    // Each phone is told whether the call is on it (ADR 0029, section 4).
    private Task SendCallAsync() =>
        Task.WhenAll(connections.All().Select(entry =>
            hub.Clients.Client(entry.Connection).SendAsync(PhoneLinkContract.CallChanged, desk.CallFor(entry.Phone))));
}
