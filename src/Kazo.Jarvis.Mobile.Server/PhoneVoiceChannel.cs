using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.SignalR;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// Carries what <see cref="PhoneVoiceDesk"/> sends to one phone over the hub (ADR 0029, section 8). The voice is a
/// SignalR client result: the call returns once the phone has played the sentence.
/// </summary>
public sealed class PhoneVoiceChannel : IPhoneVoiceChannel
{
    private readonly IHubContext<PhoneLinkHub> hub;
    private readonly PhoneConnections connections;

    /// <summary>Creates the channel.</summary>
    /// <param name="hub">The connected phones.</param>
    /// <param name="connections">The connections of each phone.</param>
    public PhoneVoiceChannel(IHubContext<PhoneLinkHub> hub, PhoneConnections connections)
    {
        this.hub = hub;
        this.connections = connections;
    }

    /// <inheritdoc />
    public Task ListenNowAsync(string phone, long turn) => SendAsync(phone, PhoneLinkContract.ListenNow, turn);

    /// <inheritdoc />
    public Task StopListeningAsync(string phone, long turn) => SendAsync(phone, PhoneLinkContract.StopListening, turn);

    /// <inheritdoc />
    public async Task<bool> PlayAsync(string phone, PhoneVoiceClip clip, CancellationToken cancellationToken)
    {
        if (connections.LatestOf(phone) is not { } connection)
        {
            return false;
        }

        return await hub.Clients.Client(connection).InvokeAsync<bool>(PhoneLinkContract.PlayVoice, clip, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task StopVoiceAsync(string phone) =>
        connections.LatestOf(phone) is { } connection
            ? hub.Clients.Client(connection).SendAsync(PhoneLinkContract.StopVoice)
            : Task.CompletedTask;

    private Task SendAsync(string phone, string method, long turn) =>
        connections.LatestOf(phone) is { } connection
            ? hub.Clients.Client(connection).SendAsync(method, turn)
            : Task.CompletedTask;
}
