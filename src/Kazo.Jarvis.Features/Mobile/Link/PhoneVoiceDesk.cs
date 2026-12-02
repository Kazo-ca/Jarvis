using System.Collections.Concurrent;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Audio;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Features.Mobile.Link;

/// <summary>
/// The voice of the phones on the PC side (ADR 0029), without any network. It turns what a phone asks (a recording
/// sent, a stop, a call, a tap during the call) into kernel messages, gives the voice slices the microphone and the
/// output of each phone (<see cref="IDeviceAudio"/>), and tells a phone when to open and close its microphone. It has
/// no rule of its own: the state machine decides when a turn listens, the transcription when it ends.
/// </summary>
public sealed partial class PhoneVoiceDesk : IDeviceAudio, IEventHandler<TurnStarted>, IEventHandler<AssistantStateChanged>
{
    /// <summary>What the microphone of a phone keeps, for the listening of a turn.</summary>
    private static readonly TimeSpan FeedLength = TimeSpan.FromSeconds(10);

    private readonly IMessageBus bus;
    private readonly IAssistantStateReader state;
    private volatile IPhoneVoiceChannel? channel;
    private readonly ILogger logger;
    private readonly ConcurrentDictionary<string, MicrophoneFeed> feeds = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> connected = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private (TurnId Turn, string? Phone) listening = (TurnId.None, null);

    /// <summary>Creates the desk.</summary>
    /// <param name="bus">Where the phone's requests go.</param>
    /// <param name="state">The assistant state, to refuse a recording while Jarvis is busy.</param>
    /// <param name="channel">The way to the phones; none in a host without the phone server.</param>
    /// <param name="logger">Logs what was refused.</param>
    public PhoneVoiceDesk(IMessageBus bus, IAssistantStateReader state, IPhoneVoiceChannel? channel = null, ILogger<PhoneVoiceDesk>? logger = null)
    {
        this.bus = bus;
        this.state = state;
        this.channel = channel;
        this.logger = logger ?? NullLogger<PhoneVoiceDesk>.Instance;
    }

    /// <summary>
    /// Gives the way to the phones once the phone server runs, or takes it back when it stops (<see langword="null"/>).
    /// The Windows host opens that server on its own services after start-up (ADR 0028, section 3), so the channel
    /// cannot come through the constructor there.
    /// </summary>
    /// <param name="to">The way to the phones, or <see langword="null"/>.</param>
    public void Attach(IPhoneVoiceChannel? to) => channel = to;

    /// <summary>A paired phone is reached; it may have more than one connection.</summary>
    /// <param name="phone">The name of the phone.</param>
    public void Connected(string phone) => connected.AddOrUpdate(phone, 1, (_, count) => count + 1);

    /// <summary>A connection of a paired phone is gone.</summary>
    /// <param name="phone">The name of the phone.</param>
    public void Disconnected(string phone)
    {
        if (connected.AddOrUpdate(phone, 0, (_, count) => Math.Max(0, count - 1)) == 0)
        {
            connected.TryRemove(new KeyValuePair<string, int>(phone, 0));
        }
    }

    /// <inheritdoc />
    public IMicrophoneSource? MicrophoneOf(string device) =>
        IsReached(device) ? FeedOf(device) : null;

    /// <inheritdoc />
    public IAudioPlayback? PlaybackOf(string device) =>
        IsReached(device) && channel is not null ? new PhoneOutput(channel, device, logger) : null;

    /// <summary>The orb was tapped during a call (ADR 0029, section 2): the state machine decides what it means.</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <param name="cancellationToken">Cancels the publication.</param>
    /// <returns>When it is published.</returns>
    public ValueTask ActivateAsync(string phone, CancellationToken cancellationToken = default) =>
        bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Phone) { Device = phone }, cancellationToken);

    /// <summary>Stop Jarvis without listening again (ADR 0029, section 1).</summary>
    /// <param name="cancellationToken">Cancels the publication.</param>
    /// <returns>When it is published.</returns>
    public ValueTask StopAsync(CancellationToken cancellationToken = default) =>
        bus.PublishAsync<AssistantInput>(new StopRequested(), cancellationToken);

    /// <summary>Start the live call on <paramref name="phone"/> (ADR 0029, section 4).</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <param name="cancellationToken">Cancels the publication.</param>
    /// <returns>When it is published.</returns>
    public ValueTask StartCallAsync(string phone, CancellationToken cancellationToken = default) =>
        bus.PublishAsync(new CallStartRequested(phone), cancellationToken);

    /// <summary>Hang up (ADR 0029, section 4).</summary>
    /// <param name="cancellationToken">Cancels the publication.</param>
    /// <returns>When it is published.</returns>
    public ValueTask EndCallAsync(CancellationToken cancellationToken = default) =>
        bus.PublishAsync(new CallEndRequested(), cancellationToken);

    /// <summary>
    /// A recording sent with "Send" (ADR 0029, sections 1 and 3): the WAV of <see cref="PhoneWav"/>, no longer than
    /// <see cref="PhoneLinkContract.LongestRecording"/>, taken only while Jarvis is at rest.
    /// </summary>
    /// <param name="phone">The name of the phone.</param>
    /// <param name="file">The blocks of the file.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>Whether it was taken; the phone keeps it otherwise.</returns>
    public async Task<bool> SubmitRecordingAsync(string phone, IAsyncEnumerable<byte[]> file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        var longest = PhoneWav.HeaderBytes + (MicrophoneFormat.SamplesFor(PhoneLinkContract.LongestRecording) * 2);
        using var received = new MemoryStream();
        var tooLong = false;
        await foreach (var block in file.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            // The stream is read to its end even when too long, so the phone's sending finishes cleanly.
            tooLong |= received.Length + block.Length > longest;
            if (!tooLong)
            {
                received.Write(block);
            }
        }

        if (tooLong || !PhoneWav.TryRead(received.GetBuffer().AsSpan(0, (int)received.Length), out var samples))
        {
            LogRecordingRefused(phone, tooLong ? "too long" : "not a 16 kHz mono 16-bit WAV");
            return false;
        }

        // Like a text, a recording waits for the rest (US4.6): the phone keeps it and may send it again.
        if (state.Current.Phase != AssistantPhase.Idle)
        {
            LogRecordingRefused(phone, $"Jarvis is {state.Current.Phase}");
            return false;
        }

        LogRecordingTaken(phone, received.Length, samples.Length / (double)MicrophoneFormat.SampleRate);
        await bus.PublishAsync<AssistantInput>(new RecordingSubmitted(samples, phone), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// The live sound of a turn (ADR 0029, section 2), taken only from the phone whose turn it is and only while it
    /// listens; it goes to the phone's microphone, which the transcription reads.
    /// </summary>
    /// <param name="phone">The name of the phone.</param>
    /// <param name="turn">The turn number the phone streams for.</param>
    /// <param name="blocks">Signed 16-bit PCM, 16 kHz, mono.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>When the stream ended, or was no longer wanted.</returns>
    public async Task AcceptUtteranceAsync(string phone, long turn, IAsyncEnumerable<byte[]> blocks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var feed = IsReached(phone) ? FeedOf(phone) : null;
        long kept = 0;
        long dropped = 0;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        LogUtteranceStarted(phone, turn, feed is not null && IsListening(phone, turn) ? "listened to" : "not listened to (another turn, or the phone is not reached)");
        try
        {
            await foreach (var block in blocks.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                if (feed is null || !IsListening(phone, turn))
                {
                    // Read to the end without keeping: the phone stops at StopListening.
                    dropped += block.Length;
                    continue;
                }

                kept += block.Length;
                feed.Write(PhonePcm.ToSamples(block));
            }
        }
        finally
        {
            // Bytes kept far below 32 000 per second of listening mean the microphone of the phone gave little or nothing.
            LogUtteranceEnded(phone, turn, kept, dropped, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(TurnStarted message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // A recording is already heard: only a live turn opens the phone's microphone.
        if (message.Input != TurnInput.Voice || message.Device is not { } phone || message.Recording is not null)
        {
            return;
        }

        lock (gate)
        {
            listening = (message.Turn, phone);
        }

        if (channel is null)
        {
            LogNoChannel(phone, message.Turn.Value);
            return;
        }

        await channel.ListenNowAsync(phone, message.Turn.Value).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(AssistantStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var before = message.Previous;
        var stillListening = message.Current.Phase == AssistantPhase.Listening && message.Current.CurrentTurn == before.CurrentTurn;
        if (before.Phase != AssistantPhase.Listening || before.TurnDevice is not { } phone || stillListening)
        {
            return;
        }

        lock (gate)
        {
            if (listening.Turn != before.CurrentTurn)
            {
                // A recording turn: the phone opened nothing.
                return;
            }

            listening = (TurnId.None, null);
        }

        if (channel is not null)
        {
            await channel.StopListeningAsync(phone, before.CurrentTurn.Value).ConfigureAwait(false);
        }
    }

    private MicrophoneFeed FeedOf(string device) => feeds.GetOrAdd(device, _ => new MicrophoneFeed(FeedLength));

    private bool IsReached(string device) => connected.TryGetValue(device, out var count) && count > 0;

    private bool IsListening(string phone, long turn)
    {
        lock (gate)
        {
            return listening.Turn.Value == turn && string.Equals(listening.Phone, phone, StringComparison.Ordinal);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "A recording from {Phone} was taken: {Bytes} bytes, {Seconds:F1} s.")]
    private partial void LogRecordingTaken(string phone, long bytes, double seconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "The microphone stream of {Phone} for turn {Turn} starts: {Outcome}.")]
    private partial void LogUtteranceStarted(string phone, long turn, string outcome);

    [LoggerMessage(Level = LogLevel.Information, Message = "The microphone stream of {Phone} for turn {Turn} ended after {Elapsed:F0} ms: {Kept} bytes kept, {Dropped} dropped.")]
    private partial void LogUtteranceEnded(string phone, long turn, long kept, long dropped, double elapsed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Turn {Turn} listens to {Phone}, but the phone server is not open: the phone is not told to open its microphone.")]
    private partial void LogNoChannel(string phone, long turn);

    [LoggerMessage(Level = LogLevel.Information, Message = "A recording from {Phone} was refused: {Reason}")]
    private partial void LogRecordingRefused(string phone, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A sentence could not be played on {Phone}; the voice of this sentence is lost")]
    private static partial void LogVoiceLost(ILogger logger, Exception exception, string phone);

    /// <summary>The output of one phone: each clip becomes 16-bit PCM and waits until the phone has played it.</summary>
    private sealed class PhoneOutput(IPhoneVoiceChannel channel, string phone, ILogger logger) : IAudioPlayback
    {
        public string? SelectedOutput => null;

        public IReadOnlyList<AudioDevice> ListOutputs() => [];

        public void SelectOutput(string? deviceId)
        {
            // The phone plays on its own output.
        }

        public async ValueTask PlayAsync(AudioClip clip, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(clip);
            try
            {
                await channel.PlayAsync(phone, new PhoneVoiceClip(Guid.NewGuid(), PhonePcm.FromSamples(clip.Samples.Span), clip.SampleRate), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Stopped (US1.12): the speech slice knows.
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // ADR 0029, section 5 (provisional): a phone gone loses the voice, the PC stays silent.
                LogVoiceLost(logger, exception, phone);
            }
        }

        public void StopAll() => _ = channel.StopVoiceAsync(phone);
    }
}
