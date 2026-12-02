using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// The link to the PC over SignalR (ADR 0028, section 3). It keeps trying while the PC is unreachable (US4.12): a
/// lost link comes back by itself, and a first attempt that fails is tried again after <see cref="RetryDelay"/>.
/// <para>
/// It also carries the voice (ADR 0029, section 8): when a turn of the call listens to this phone it opens the
/// microphone and streams it until the PC says the listening is over; each sentence of Jarvis is played on the
/// speaker, and the PC is answered once it is played, so the PC keeps the pace of its voice queue.
/// </para>
/// </summary>
public sealed partial class SignalRPcLink : IPcLink, IAsyncDisposable
{
    /// <summary>The wait between two attempts while the PC does not answer.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private readonly HubConnection connection;
    private readonly TimeProvider time;
    private readonly ILogger<SignalRPcLink> logger;
    private readonly IPhoneMicrophone microphone;
    private readonly IPhoneSpeaker speaker;
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stopping = new();
    private List<PhoneExchange> exchanges = [];
    private int started;
    private (long Turn, IPhoneCapture Capture)? capture;

    /// <summary>Creates the link; nothing is sent before <see cref="StartAsync"/>.</summary>
    /// <param name="options">Where the PC is.</param>
    /// <param name="time">The clock of the retries.</param>
    /// <param name="logger">Logs the failed attempts.</param>
    /// <param name="microphone">The microphone of the phone, for the call.</param>
    /// <param name="speaker">The speaker of the phone, for the voice of Jarvis.</param>
    /// <param name="lifetime">
    /// The life of the host, when it has one (the Web host): the link stops when the host stops, so that a phone page
    /// kept by a disconnected circuit does not hold the hub open and delay the shutdown. The MAUI host has none.
    /// </param>
    public SignalRPcLink(
        PcLinkOptions options,
        TimeProvider time,
        ILogger<SignalRPcLink> logger,
        IPhoneMicrophone microphone,
        IPhoneSpeaker speaker,
        IHostApplicationLifetime? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.time = time;
        this.logger = logger;
        this.microphone = microphone;
        this.speaker = speaker;

        var hub = new Uri(options.Address, PhoneLinkContract.HubPath);
        connection = new HubConnectionBuilder()
            .WithUrl(hub, http => http.AccessTokenProvider = () => Task.FromResult<string?>(options.Token))
            .WithAutomaticReconnect(new ForeverRetry())
            .Build();

        connection.On<PhoneOrbState>(PhoneLinkContract.OrbChanged, orb => Update(() => Orb = orb));
        connection.On<PhoneExchange>(PhoneLinkContract.Answered, exchange => Update(() => exchanges = [.. exchanges, exchange]));
        connection.On<PhoneCallState>(PhoneLinkContract.CallChanged, call => Update(() => Call = call));
        // The handlers return at once: the microphone and the voice run beside the link, so a stop gets through.
        connection.On<long>(PhoneLinkContract.ListenNow, turn => _ = ListenAsync(turn));
        connection.On<long>(PhoneLinkContract.StopListening, turn => _ = StopListeningAsync(turn));
        connection.On<PhoneVoiceClip>(PhoneLinkContract.PlayVoice, clip => _ = PlayAsync(clip));
        connection.On(PhoneLinkContract.StopVoice, speaker.Stop);
        connection.Reconnecting += _ => SetStatusAsync(PcLinkStatus.Reconnecting);
        connection.Reconnected += _ => RefreshAsync(CancellationToken.None);
        connection.Closed += _ => RetryLaterAsync();
        lifetime?.ApplicationStopping.Register(() => _ = StopAsync());
    }

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public PcLinkStatus Status { get; private set; } = PcLinkStatus.Stopped;

    /// <inheritdoc />
    public PhoneOrbState Orb { get; private set; } = PhoneOrbState.Initial;

    /// <inheritdoc />
    public IReadOnlyList<PhoneExchange> Exchanges
    {
        get
        {
            lock (gate)
            {
                return exchanges;
            }
        }
    }

    /// <inheritdoc />
    public PhoneCallState Call { get; private set; } = PhoneCallState.None;

    /// <inheritdoc />
    public bool Listening { get; private set; }

    /// <inheritdoc />
    public bool Speaking { get; private set; }

    /// <inheritdoc />
    public int SentencesPlayed { get; private set; }

    /// <inheritdoc />
    public NativeAvailability? MicrophoneProblem { get; private set; }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref started, 1) == 1)
        {
            return;
        }

        await SetStatusAsync(PcLinkStatus.Connecting).ConfigureAwait(false);
        await TryConnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> SubmitTextAsync(string text, CancellationToken cancellationToken = default)
    {
        if (Status != PcLinkStatus.Connected)
        {
            return false;
        }

        try
        {
            return await connection.InvokeAsync<bool>(PhoneLinkContract.SubmitText, text, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HubException or InvalidOperationException or IOException)
        {
            LogSendFailed(exception);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> SubmitRecordingAsync(byte[] wav, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(wav);
        if (Status != PcLinkStatus.Connected)
        {
            return false;
        }

        try
        {
            return await connection.InvokeAsync<bool>(PhoneLinkContract.SubmitRecording, Blocks(wav), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HubException or InvalidOperationException or IOException)
        {
            LogSendFailed(exception);
            return false;
        }
    }

    /// <inheritdoc />
    public Task<bool> StopJarvisAsync(CancellationToken cancellationToken = default) => SendAsync(PhoneLinkContract.Stop, cancellationToken);

    /// <inheritdoc />
    public Task<bool> StartCallAsync(CancellationToken cancellationToken = default) => SendAsync(PhoneLinkContract.StartCall, cancellationToken);

    /// <inheritdoc />
    public Task<bool> EndCallAsync(CancellationToken cancellationToken = default) => SendAsync(PhoneLinkContract.EndCall, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ActivateAsync(CancellationToken cancellationToken = default) => SendAsync(PhoneLinkContract.Activate, cancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopListeningAsync(0).ConfigureAwait(false);
        speaker.Stop();
        await stopping.CancelAsync().ConfigureAwait(false);
        await connection.DisposeAsync().ConfigureAwait(false);
        stopping.Dispose();
    }

    // The WAV in blocks small enough for one SignalR message each (ADR 0029, section 8).
    private static async IAsyncEnumerable<byte[]> Blocks(byte[] wav)
    {
        for (var offset = 0; offset < wav.Length; offset += PhoneLinkContract.RecordingBlockBytes)
        {
            yield return wav[offset..Math.Min(wav.Length, offset + PhoneLinkContract.RecordingBlockBytes)];
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private async Task<bool> SendAsync(string method, CancellationToken cancellationToken)
    {
        if (Status != PcLinkStatus.Connected)
        {
            return false;
        }

        try
        {
            await connection.InvokeAsync(method, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is HubException or InvalidOperationException or IOException)
        {
            LogSendFailed(exception);
            return false;
        }
    }

    /// <summary>A turn of the call listens to this phone: the microphone opens and streams until the PC says stop.</summary>
    private async Task ListenAsync(long turn)
    {
        await StopListeningAsync(0).ConfigureAwait(false);
        IPhoneCapture opened;
        try
        {
            opened = await microphone.StartAsync(stopping.Token).ConfigureAwait(false);
        }
        catch (NativeUnavailableException exception)
        {
            // The PC would wait for sound that never comes: it is told to stop, and the screen says why.
            LogMicrophoneUnavailable(exception.Availability.Reason);
            Update(() => MicrophoneProblem = exception.Availability);
            await SendAsync(PhoneLinkContract.Stop, CancellationToken.None).ConfigureAwait(false);
            return;
        }

        lock (gate)
        {
            capture = (turn, opened);
        }

        Update(() => (Listening, MicrophoneProblem) = (true, null));
        try
        {
            await connection.SendAsync(PhoneLinkContract.StreamUtterance, turn, opened.Blocks, stopping.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HubException or InvalidOperationException or IOException or OperationCanceledException)
        {
            LogSendFailed(exception);
            await StopListeningAsync(turn).ConfigureAwait(false);
        }
    }

    /// <summary>Closes the microphone of <paramref name="turn"/>, or of any turn for 0.</summary>
    private async Task StopListeningAsync(long turn)
    {
        IPhoneCapture? closing = null;
        lock (gate)
        {
            if (capture is { } open && (turn == 0 || open.Turn == turn))
            {
                closing = open.Capture;
                capture = null;
            }
        }

        if (closing is not null)
        {
            await closing.DisposeAsync().ConfigureAwait(false);
            Update(() => Listening = false);
        }
    }

    /// <summary>A sentence of Jarvis: played, then the PC is told, so its voice queue goes on.</summary>
    private async Task PlayAsync(PhoneVoiceClip clip)
    {
        Update(() => Speaking = true);
        var played = false;
        try
        {
            played = await speaker.PlayAsync(clip, stopping.Token).ConfigureAwait(false);
            Update(() => SentencesPlayed++);
        }
        catch (OperationCanceledException)
        {
            // The link stops.
        }
        finally
        {
            Update(() => Speaking = false);
        }

        try
        {
            await connection.SendAsync(PhoneLinkContract.VoicePlayed, clip.Id, played, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HubException or InvalidOperationException or IOException)
        {
            // The PC stops waiting by itself after the length of the sentence.
            LogSendFailed(exception);
        }
    }

    private async Task StopAsync()
    {
        try
        {
            await stopping.CancelAsync().ConfigureAwait(false);
            await connection.StopAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // Already disposed with its page.
        }
    }

    private async Task TryConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await connection.StartAsync(cancellationToken).ConfigureAwait(false);
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException
            or HubException or TimeoutException || (exception is OperationCanceledException && !stopping.IsCancellationRequested))
        {
            LogConnectFailed(exception);
            await RetryLaterAsync().ConfigureAwait(false);
        }
    }

    // A refused token closes the connection right after it opens: Closed lands here too, like a PC that never answered.
    private async Task RetryLaterAsync()
    {
        if (stopping.IsCancellationRequested)
        {
            return;
        }

        await SetStatusAsync(PcLinkStatus.Unreachable).ConfigureAwait(false);
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(RetryDelay, time, stopping.Token).ConfigureAwait(false);
                if (connection.State == HubConnectionState.Disconnected)
                {
                    await TryConnectAsync(stopping.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Disposed: the phone page is gone.
            }
            catch (ObjectDisposedException)
            {
                // Disposed while waiting.
            }
        });
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var snapshot = await connection.InvokeAsync<PhoneSnapshot>(PhoneLinkContract.GetSnapshot, cancellationToken).ConfigureAwait(false);
        lock (gate)
        {
            Orb = snapshot.Orb;
            exchanges = [.. snapshot.Exchanges];
            Call = snapshot.Call;
            Status = PcLinkStatus.Connected;
        }

        Changed?.Invoke();
    }

    private Task SetStatusAsync(PcLinkStatus status)
    {
        Update(() => Status = status);
        return Task.CompletedTask;
    }

    private void Update(Action change)
    {
        lock (gate)
        {
            change();
        }

        Changed?.Invoke();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC was not reached; trying again later.")]
    private partial void LogConnectFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The microphone could not open for the call: {Reason}")]
    private partial void LogMicrophoneUnavailable(string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A request could not be sent to the PC.")]
    private partial void LogSendFailed(Exception exception);

    /// <summary>Tries again every few seconds, forever: the phone waits for its PC (US4.12).</summary>
    private sealed class ForeverRetry : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            retryContext.PreviousRetryCount == 0 ? TimeSpan.Zero : RetryDelay;
    }
}
