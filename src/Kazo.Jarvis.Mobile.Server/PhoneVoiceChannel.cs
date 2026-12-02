using System.Collections.Concurrent;
using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// Carries what <see cref="PhoneVoiceDesk"/> sends to one phone over the hub (ADR 0029, section 8). A sentence is
/// sent, then waited for until the phone says it was played (<see cref="PhoneLinkContract.VoicePlayed"/>), the phone
/// goes away, or the sentence has had far more than its length.
/// </summary>
public sealed partial class PhoneVoiceChannel : IPhoneVoiceChannel
{
    private readonly IHubContext<PhoneLinkHub> hub;
    private readonly PhoneConnections connections;
    private readonly ILogger logger;
    private readonly ConcurrentDictionary<Guid, (string Phone, TaskCompletionSource<bool> Played)> waiting = new();

    /// <summary>What a sentence may take beyond its length before the PC stops waiting (a phone that went silent).</summary>
    public static readonly TimeSpan PlayMargin = TimeSpan.FromSeconds(10);

    /// <summary>Creates the channel.</summary>
    /// <param name="hub">The connected phones.</param>
    /// <param name="connections">The connections of each phone.</param>
    /// <param name="logger">Logs each sentence sent and what became of it.</param>
    public PhoneVoiceChannel(IHubContext<PhoneLinkHub> hub, PhoneConnections connections, ILogger<PhoneVoiceChannel>? logger = null)
    {
        this.logger = logger ?? NullLogger<PhoneVoiceChannel>.Instance;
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
            LogNoLink(phone, PhoneLinkContract.PlayVoice);
            return false;
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var played = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting[clip.Id] = (phone, played);
        try
        {
            await hub.Clients.Client(connection).SendAsync(PhoneLinkContract.PlayVoice, clip, cancellationToken).ConfigureAwait(false);
            var done = await played.Task.WaitAsync(clip.Duration + PlayMargin, cancellationToken).ConfigureAwait(false);
            LogPlayed(phone, clip.Id, clip.Pcm.Length, clip.SampleRate, clip.Duration.TotalMilliseconds, done ? "played to the end" : "stopped or lost on the phone", System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return done;
        }
        catch (TimeoutException)
        {
            LogNeverPlayed(phone, clip.Id, clip.Duration.TotalMilliseconds, (clip.Duration + PlayMargin).TotalMilliseconds);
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

    private Task SendAsync(string phone, string method, long turn)
    {
        if (connections.LatestOf(phone) is not { } connection)
        {
            LogNoLink(phone, method);
            return Task.CompletedTask;
        }

        LogSent(phone, method, turn);
        return hub.Clients.Client(connection).SendAsync(method, turn);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Phone {Phone} has no open link: {Method} was not sent.")]
    private partial void LogNoLink(string phone, string method);

    [LoggerMessage(Level = LogLevel.Information, Message = "To phone {Phone}: {Method} for turn {Turn}.")]
    private partial void LogSent(string phone, string method, long turn);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sentence {Clip} on phone {Phone}: {Bytes} bytes of PCM at {SampleRate} Hz ({Length:F0} ms), {Outcome} after {Elapsed:F0} ms.")]
    private partial void LogPlayed(string phone, Guid clip, int bytes, int sampleRate, double length, string outcome, double elapsed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sentence {Clip} on phone {Phone} ({Length:F0} ms): the phone never said it was played, the PC stopped waiting after {Waited:F0} ms.")]
    private partial void LogNeverPlayed(string phone, Guid clip, double length, double waited);
}
