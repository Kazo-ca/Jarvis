using Kazo.Jarvis.Features.Mobile.Calls;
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
    private readonly PhoneNoticeDesk notices;
    private readonly PhoneRingDesk? rings;

    /// <summary>Creates the broadcast.</summary>
    /// <param name="desk">The PC side of the link.</param>
    /// <param name="hub">The connected phones.</param>
    /// <param name="connections">The connections of each phone, to tell each one how it sees the call.</param>
    /// <param name="notices">The notifications of the phones (ADR 0030).</param>
    /// <param name="rings">The calls from Jarvis (ADR 0032); none in a host without them.</param>
    public PhoneLinkBroadcast(PhoneLinkDesk desk, IHubContext<PhoneLinkHub> hub, PhoneConnections connections, PhoneNoticeDesk notices, PhoneRingDesk? rings = null)
    {
        this.rings = rings;
        this.desk = desk;
        this.hub = hub;
        this.connections = connections;
        this.notices = notices;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        desk.OrbChanged += SendOrbAsync;
        desk.Answered += SendAnswerAsync;
        desk.CallChanged += SendCallAsync;
        notices.Notified += SendNoticeAsync;
        notices.Withdrawn += SendWithdrawAsync;
        notices.ConfirmOnPhone += ConfirmOnPhoneAsync;
        if (rings is not null)
        {
            rings.Ringing += RingAsync;
            rings.RingCancelled += CancelRingAsync;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        desk.OrbChanged -= SendOrbAsync;
        desk.Answered -= SendAnswerAsync;
        desk.CallChanged -= SendCallAsync;
        notices.Notified -= SendNoticeAsync;
        notices.Withdrawn -= SendWithdrawAsync;
        notices.ConfirmOnPhone -= ConfirmOnPhoneAsync;
        if (rings is not null)
        {
            rings.Ringing -= RingAsync;
            rings.RingCancelled -= CancelRingAsync;
        }

        return Task.CompletedTask;
    }

    private Task SendOrbAsync(PhoneOrbState orb) => hub.Clients.All.SendAsync(PhoneLinkContract.OrbChanged, orb);

    private Task SendAnswerAsync(PhoneExchange exchange) => hub.Clients.All.SendAsync(PhoneLinkContract.Answered, exchange);

    // Every paired phone that is reached gets the notice (ADR 0030, section 3).
    private Task SendNoticeAsync(PhoneNotice notice) => hub.Clients.All.SendAsync(PhoneLinkContract.Notify, notice);

    private Task SendWithdrawAsync(Guid id) => hub.Clients.All.SendAsync(PhoneLinkContract.Withdraw, id);

    // Every paired phone that is reached rings (ADR 0032, section 3); the desk learns which.
    private async Task<IReadOnlyList<string>> RingAsync(PhoneRing ring)
    {
        var open = connections.All();
        await Task.WhenAll(open.Select(entry => hub.Clients.Client(entry.Connection).SendAsync(PhoneLinkContract.Ring, ring))).ConfigureAwait(false);
        return [.. open.Select(entry => entry.Phone).Distinct(StringComparer.Ordinal)];
    }

    // The phone that answered or declined stopped by itself; every other link stops ringing.
    private Task CancelRingAsync(Guid ring, string? except) =>
        Task.WhenAll(connections.All()
            .Where(entry => except is null || !string.Equals(entry.Phone, except, StringComparison.Ordinal))
            .Select(entry => hub.Clients.Client(entry.Connection).SendAsync(PhoneLinkContract.CancelRing, ring)));

    // Only the phone of the call shows the unlock prompt (ADR 0032, section 6).
    private Task ConfirmOnPhoneAsync(string phone, PhoneConfirmation confirmation) =>
        Task.WhenAll(connections.All()
            .Where(entry => string.Equals(entry.Phone, phone, StringComparison.Ordinal))
            .Select(entry => hub.Clients.Client(entry.Connection).SendAsync(PhoneLinkContract.ConfirmOnPhone, confirmation)));

    // Each phone is told whether the call is on it (ADR 0029, section 4).
    private Task SendCallAsync() =>
        Task.WhenAll(connections.All().Select(entry =>
            hub.Clients.Client(entry.Connection).SendAsync(PhoneLinkContract.CallChanged, desk.CallFor(entry.Phone))));
}
