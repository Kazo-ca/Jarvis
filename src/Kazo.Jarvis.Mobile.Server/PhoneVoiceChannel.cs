using System.Collections.Concurrent;
using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.SignalR;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// Carries what <see cref="PhoneVoiceDesk"/> sends to one phone over the hub (ADR 0029, section 8). A sentence is
/// sent, then waited for until the phone says it was played (<see cref="PhoneLinkContract.VoicePlayed"/>), the phone
/// goes away, or the sentence has had far more than its length.
/// </summary>
public sealed class PhoneVoiceChannel : IPhoneVoiceChannel
{
    private readonly IHubContext<PhoneLinkHub> hub;
    private readonly PhoneConnections connections;
    private readonly ConcurrentDictionary<Guid, (string Phone, TaskCompletionSource<bool> Played)> waiting = new();

    /// <summary>What a sentence may take beyond its length before the PC stops waiting (a phone that went silent).</summary>
    public static readonly TimeSpan PlayMargin = TimeSpan.FromSeconds(10);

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
        ArgumentNullException.ThrowIfNull(clip);
        if (connections.LatestOf(phone) is not { } connection)
        {
            return false;
        }

        var played = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting[clip.Id] = (phone, played);
        try
        {
            await hub.Clients.Client(connection).SendAsync(PhoneLinkContract.PlayVoice, clip, cancellationToken).ConfigureAwait(false);
            return await played.Task.WaitAsync(clip.Duration + PlayMargin, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            waiting.TryRemove(clip.Id, out _);
        }
    }

    /// <summary>The phone played a sentence, or stopped it.</summary>
    /// <param name="phone">The phone that says so.</param>
    /// <param name="clip">The identity of the sentence.</param>
    /// <param name="played">Whether it was played to the end.</param>
    public void Played(string phone, Guid clip, bool played)
    {
        if (waiting.TryGetValue(clip, out var entry) && string.Equals(entry.Phone, phone, StringComparison.Ordinal))
        {
            entry.Played.TrySetResult(played);
        }
    }

    /// <summary>A phone is gone: the sentences it was playing are not waited for any more.</summary>
    /// <param name="phone">The phone.</param>
    public void Gone(string phone)
    {
        if (connections.LatestOf(phone) is not null)
        {
            return;
        }

        foreach (var entry in waiting.Values.Where(entry => string.Equals(entry.Phone, phone, StringComparison.Ordinal)))
        {
            entry.Played.TrySetResult(false);
        }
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
