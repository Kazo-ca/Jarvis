using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// The link to the PC over SignalR (ADR 0028, section 3). It reaches the PC kept by <see cref="IPairedPcStore"/>, with
/// the token of this phone and the certificate pinned at pairing, and follows a PC paired or forgotten later. It keeps
/// trying while the PC is unreachable (US4.12): a lost link comes back by itself, and a first attempt that fails is
/// tried again after <see cref="RetryDelay"/>.
/// <para>
/// It also carries the voice (ADR 0029, section 8): when a turn of the call listens to this phone it opens the
/// microphone and streams it until the PC says the listening is over; each sentence of Jarvis is played on the
/// speaker, and the PC is answered once it is played, so the PC keeps the pace of its voice queue.
/// </para>
/// <para>
/// And the notifications (ADR 0030): a notice of the PC is shown by <see cref="IPhoneNotifications"/>, a withdrawn one
/// removed, and "Approve" or "Refuse" pressed in a notification goes back to the PC. In the MAUI host the link belongs
/// to the kept service, not to the screen, so it lives with the screen off.
/// </para>
/// </summary>
public sealed partial class SignalRPcLink : IPcLink, IAsyncDisposable
{
    /// <summary>The wait between two attempts while the PC does not answer.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private readonly IPairedPcStore store;
    private readonly TimeProvider time;
    private readonly ILogger<SignalRPcLink> logger;
    private readonly IPhoneMicrophone microphone;
    private readonly IPhoneSpeaker speaker;
    private readonly IPhoneNotifications? notifications;
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stopping = new();
    private readonly SemaphoreSlim turn = new(1, 1);
    private Attempt? current;
    private List<PhoneExchange> exchanges = [];
    private int started;
    private (long Turn, IPhoneCapture Capture)? capture;
    private PhoneNotice? openRequest;

    /// <summary>Creates the link; nothing is sent before <see cref="StartAsync"/>.</summary>
    /// <param name="store">The PC the phone is paired with.</param>
    /// <param name="time">The clock of the retries.</param>
    /// <param name="logger">Logs the failed attempts.</param>
    /// <param name="microphone">The microphone of the phone, for the call.</param>
    /// <param name="speaker">The speaker of the phone, for the voice of Jarvis.</param>
    /// <param name="notifications">The notifications of the phone (ADR 0030); none in a host without them.</param>
    /// <param name="lifetime">
    /// The life of the host, when it has one (the Web host): the link stops when the host stops, so that a phone page
    /// kept by a disconnected circuit does not hold the hub open and delay the shutdown. The MAUI host has none.
    /// </param>
    public SignalRPcLink(
        IPairedPcStore store,
        TimeProvider time,
        ILogger<SignalRPcLink> logger,
        IPhoneMicrophone microphone,
        IPhoneSpeaker speaker,
        IPhoneNotifications? notifications = null,
        IHostApplicationLifetime? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        this.store = store;
        this.time = time;
        this.logger = logger;
        this.microphone = microphone;
        this.speaker = speaker;
        this.notifications = notifications;
        if (notifications is not null)
        {
            notifications.Answered += OnNotificationAnswered;
        }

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
    public PhoneNotice? OpenRequest
    {
        get
        {
            lock (gate)
            {
                return openRequest;
            }
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref started, 1) == 1)
        {
            return;
        }

        store.Changed += OnPairedChanged;
        await ReachPairedAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> SubmitTextAsync(string text, CancellationToken cancellationToken = default)
    {
        if (Status != PcLinkStatus.Connected || current is not { } attempt)
        {
            return false;
        }

        try
        {
            return await attempt.Connection.InvokeAsync<bool>(PhoneLinkContract.SubmitText, text, cancellationToken).ConfigureAwait(false);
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
        if (Status != PcLinkStatus.Connected || current is not { } attempt)
        {
            return false;
        }

        try
        {
            return await attempt.Connection.InvokeAsync<bool>(PhoneLinkContract.SubmitRecording, Blocks(wav), cancellationToken).ConfigureAwait(false);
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
    public async Task<bool> AnswerConfirmationAsync(Guid id, bool approved, bool inApp, CancellationToken cancellationToken = default)
    {
        if (Status != PcLinkStatus.Connected || current is not { } attempt)
        {
            LogAnswerNotSent(id, approved, inApp, Status);
            return false;
        }

        try
        {
            var taken = await attempt.Connection.InvokeAsync<bool>(PhoneLinkContract.AnswerConfirmation, id, approved, inApp, cancellationToken).ConfigureAwait(false);
            LogAnswerSent(id, approved, inApp, taken);
            return taken;
        }
        catch (Exception exception) when (exception is HubException or InvalidOperationException or IOException)
        {
            LogSendFailed(exception);
            return false;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        store.Changed -= OnPairedChanged;
        if (notifications is not null)
        {
            notifications.Answered -= OnNotificationAnswered;
        }

        await StopListeningAsync(0).ConfigureAwait(false);
        speaker.Stop();
        await stopping.CancelAsync().ConfigureAwait(false);
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await DropAsync().ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }

        stopping.Dispose();
        turn.Dispose();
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
        if (Status != PcLinkStatus.Connected || current is not { } attempt)
        {
            return false;
        }

        try
        {
            await attempt.Connection.InvokeAsync(method, cancellationToken).ConfigureAwait(false);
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
            if (current is not { } attempt)
            {
                throw new InvalidOperationException("No PC is reached.");
            }

            await attempt.Connection.SendAsync(PhoneLinkContract.StreamUtterance, turn, opened.Blocks, stopping.Token).ConfigureAwait(false);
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
            if (current is not { } attempt)
            {
                return;
            }

            await attempt.Connection.SendAsync(PhoneLinkContract.VoicePlayed, clip.Id, played, CancellationToken.None).ConfigureAwait(false);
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
            if (current is { } attempt)
            {
                await attempt.Connection.StopAsync().ConfigureAwait(false);
            }
        }
        catch (ObjectDisposedException)
        {
            // Already disposed with its page.
        }
    }

    private void OnPairedChanged() => _ = Task.Run(async () =>
    {
        try
        {
            await ReachPairedAsync(stopping.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The phone page is gone.
        }
    });

    // One attempt per paired PC: a new pairing drops the link to the last PC, its retries and its handlers.
    private async Task ReachPairedAsync(CancellationToken cancellationToken)
    {
        Attempt attempt;
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await DropAsync().ConfigureAwait(false);
            if (await store.ReadAsync(cancellationToken).ConfigureAwait(false) is not { } pc)
            {
                PhoneNotice? dropped;
                lock (gate)
                {
                    Orb = PhoneOrbState.Initial;
                    exchanges = [];
                    Call = PhoneCallState.None;
                    dropped = openRequest;
                    openRequest = null;
                }

                if (dropped is not null)
                {
                    notifications?.Remove(dropped.Id);
                }

                SetStatus(PcLinkStatus.NotPaired);
                return;
            }

            attempt = current = new Attempt(Build(pc), CancellationTokenSource.CreateLinkedTokenSource(stopping.Token));
            SetStatus(PcLinkStatus.Connecting);
        }
        finally
        {
            turn.Release();
        }

        await TryConnectAsync(attempt, cancellationToken).ConfigureAwait(false);
    }

    private HubConnection Build(PairedPc pc)
    {
        var pin = new PinnedCertificate(pc.Fingerprint);
        var https = pc.Address.Scheme == Uri.UriSchemeHttps;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(pc.Address, PhoneLinkContract.HubPath), (HttpConnectionOptions http) =>
            {
                http.AccessTokenProvider = () => Task.FromResult<string?>(pc.Token);
                if (https)
                {
                    Pin(http, pin);
                }
            })
            .WithAutomaticReconnect(new ForeverRetry())
            .Build();

        connection.On<PhoneOrbState>(PhoneLinkContract.OrbChanged, orb =>
        {
            var before = Orb.PendingDecisions;
            Update(() => Orb = orb);

            // A request opened or closed on the PC (the badge of the orb): the screen shows it at once, even while the
            // PC is in use and no notice comes (ADR 0030, section 3).
            if ((before == 0) != (orb.PendingDecisions == 0))
            {
                _ = RefreshRequestAsync(connection);
            }
        });
        connection.On<PhoneExchange>(PhoneLinkContract.Answered, exchange => Update(() => exchanges = [.. exchanges, exchange]));
        connection.On<PhoneCallState>(PhoneLinkContract.CallChanged, call => Update(() => Call = call));
        // The handlers return at once: the microphone and the voice run beside the link, so a stop gets through.
        connection.On<long>(PhoneLinkContract.ListenNow, turn => _ = ListenAsync(turn));
        connection.On<long>(PhoneLinkContract.StopListening, turn => _ = StopListeningAsync(turn));
        connection.On<PhoneVoiceClip>(PhoneLinkContract.PlayVoice, clip => _ = PlayAsync(clip));
        connection.On(PhoneLinkContract.StopVoice, speaker.Stop);
        connection.On<PhoneNotice>(PhoneLinkContract.Notify, notice => IfCurrent(connection, () => Notice(notice)));
        connection.On<Guid>(PhoneLinkContract.Withdraw, id => IfCurrent(connection, () => Withdraw(id)));
        connection.Reconnecting += _ => IfCurrent(connection, () => SetStatus(PcLinkStatus.Reconnecting));
        connection.Reconnected += _ => current is { } attempt && attempt.Connection == connection ? RefreshAsync(attempt, CancellationToken.None) : Task.CompletedTask;
        connection.Closed += _ => current is { } attempt && attempt.Connection == connection ? RetryLaterAsync(attempt) : Task.CompletedTask;
        return connection;
    }

    // The certificate of the PC, and no other (ADR 0028, section 3), for HTTP and for the WebSocket.
    private static void Pin(HttpConnectionOptions http, PinnedCertificate pin)
    {
        if (OperatingSystem.IsBrowser())
        {
            return;
        }

        http.HttpMessageHandlerFactory = _ => pin.Handler();
        // The analyzer does not carry the guard above into the lambda.
#pragma warning disable CA1416
        http.WebSocketConfiguration = socket => socket.RemoteCertificateValidationCallback = pin.Validate;
#pragma warning restore CA1416
    }

    private async Task DropAsync()
    {
        if (current is { } attempt)
        {
            current = null;
            await attempt.Stop.CancelAsync().ConfigureAwait(false);
            await attempt.Connection.DisposeAsync().ConfigureAwait(false);
            attempt.Stop.Dispose();
        }
    }

    private async Task TryConnectAsync(Attempt attempt, CancellationToken cancellationToken)
    {
        try
        {
            await attempt.Connection.StartAsync(cancellationToken).ConfigureAwait(false);
            await RefreshAsync(attempt, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException
            or HubException or TimeoutException or System.Net.WebSockets.WebSocketException
            || (exception is OperationCanceledException && !attempt.Stop.IsCancellationRequested))
        {
            LogConnectFailed(exception);
            await RetryLaterAsync(attempt).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // Dropped for another PC, or the page is gone.
        }
    }

    // A refused token closes the connection right after it opens: Closed lands here too, like a PC that never answered.
    private Task RetryLaterAsync(Attempt attempt)
    {
        if (attempt.Stop.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        SetStatus(PcLinkStatus.Unreachable);
        var token = attempt.Stop.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(RetryDelay, time, token).ConfigureAwait(false);
                if (attempt.Connection.State == HubConnectionState.Disconnected)
                {
                    await TryConnectAsync(attempt, token).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
                // Dropped while waiting.
            }
        });
        return Task.CompletedTask;
    }

    private async Task RefreshAsync(Attempt attempt, CancellationToken cancellationToken)
    {
        var snapshot = await attempt.Connection.InvokeAsync<PhoneSnapshot>(PhoneLinkContract.GetSnapshot, cancellationToken).ConfigureAwait(false);
        if (current != attempt)
        {
            return;
        }

        PhoneNotice? stale;
        lock (gate)
        {
            Orb = snapshot.Orb;
            exchanges = [.. snapshot.Exchanges];
            Call = snapshot.Call;
            Status = PcLinkStatus.Connected;

            // A withdrawal sent while the link was down is lost: the request the phone still shows is removed here.
            stale = openRequest is { } shown && shown.Id != snapshot.OpenRequest?.Id ? shown : null;
            openRequest = snapshot.OpenRequest;
        }

        if (stale is not null)
        {
            LogNoticeStale(stale.Id);
            notifications?.Remove(stale.Id);
        }

        LogConnected(snapshot.OpenRequest is not null);
        Changed?.Invoke();
    }

    // A notice of the PC (ADR 0030, section 2): an interaction is also the request the screen shows.
    private void Notice(PhoneNotice notice)
    {
        LogNotice(notice.Id, notice.Kind, notice.Critical);
        if (notice.Kind == PhoneNoticeKind.Interaction)
        {
            Update(() => openRequest = notice);
        }

        try
        {
            notifications?.Show(notice);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNotificationFailed(exception, notice.Id);
        }
    }

    // The request is closed on the PC, or the announcement is no longer wanted: its notification goes away.
    private void Withdraw(Guid id)
    {
        LogWithdraw(id);
        Update(() =>
        {
            if (openRequest?.Id == id)
            {
                openRequest = null;
            }
        });

        try
        {
            notifications?.Remove(id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNotificationFailed(exception, id);
        }
    }

    // "Approve" or "Refuse" in a notification: not the open app, so the PC refuses to approve a critical request.
    private void OnNotificationAnswered(Guid id, bool approved) => _ = Task.Run(async () =>
    {
        try
        {
            if (!await AnswerConfirmationAsync(id, approved, inApp: false, stopping.Token).ConfigureAwait(false))
            {
                // The PC did not take it (closed, critical, not reached): the request stays on the screen of the app.
                LogNotificationAnswerRefused(id, approved);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The link stops.
        }
    });

    private async Task RefreshRequestAsync(HubConnection connection)
    {
        try
        {
            var snapshot = await connection.InvokeAsync<PhoneSnapshot>(PhoneLinkContract.GetSnapshot, stopping.Token).ConfigureAwait(false);
            if (current is { } attempt && attempt.Connection == connection)
            {
                Update(() => openRequest = snapshot.OpenRequest);
            }
        }
        catch (Exception exception) when (exception is HubException or InvalidOperationException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            LogSendFailed(exception);
        }
    }

    private Task IfCurrent(HubConnection connection, Action change)
    {
        if (current is { } attempt && attempt.Connection == connection)
        {
            change();
        }

        return Task.CompletedTask;
    }

    private void SetStatus(PcLinkStatus status) => Update(() => Status = status);

    private void Update(Action change)
    {
        lock (gate)
        {
            change();
        }

        Changed?.Invoke();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Notices: the PC is reached (a request is open: {RequestOpen})")]
    private partial void LogConnected(bool requestOpen);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notices: {Id} received ({Kind}, critical: {Critical})")]
    private partial void LogNotice(Guid id, PhoneNoticeKind kind, bool critical);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notices: {Id} withdrawn by the PC")]
    private partial void LogWithdraw(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notices: {Id} closed while the link was down, removed")]
    private partial void LogNoticeStale(Guid id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notices: the notification of {Id} could not be shown or removed")]
    private partial void LogNotificationFailed(Exception exception, Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notices: answer for {Id} (approved: {Approved}, in the app: {InApp}) taken by the PC: {Taken}")]
    private partial void LogAnswerSent(Guid id, bool approved, bool inApp, bool taken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notices: answer for {Id} (approved: {Approved}, in the app: {InApp}) not sent, the link is {Status}")]
    private partial void LogAnswerNotSent(Guid id, bool approved, bool inApp, PcLinkStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notices: the answer from the notification for {Id} (approved: {Approved}) was not taken; the request stays in the app")]
    private partial void LogNotificationAnswerRefused(Guid id, bool approved);

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC was not reached; trying again later.")]
    private partial void LogConnectFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The microphone could not open for the call: {Reason}")]
    private partial void LogMicrophoneUnavailable(string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A request could not be sent to the PC.")]
    private partial void LogSendFailed(Exception exception);

    /// <summary>The connection to one paired PC, and what stops its retries.</summary>
    private sealed record Attempt(HubConnection Connection, CancellationTokenSource Stop);

    /// <summary>Tries again every few seconds, forever: the phone waits for its PC (US4.12).</summary>
    private sealed class ForeverRetry : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            retryContext.PreviousRetryCount == 0 ? TimeSpan.Zero : RetryDelay;
    }
}
