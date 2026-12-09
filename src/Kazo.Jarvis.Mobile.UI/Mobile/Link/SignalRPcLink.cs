using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;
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
    private readonly PhoneJournal? journal;
    private readonly IPhoneNotifications? notifications;
    private readonly IIncomingCall? incomingCall;
    private readonly IPhoneUnlock? unlock;
    private readonly Lock unlockGate = new();
    private Guid? unlocking;
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stopping = new();
    private readonly SemaphoreSlim turn = new(1, 1);
    private Attempt? current;
    private List<PhoneExchange> exchanges = [];
    private int started;
    private (long Turn, IPhoneCapture Capture)? capture;
    private string? lastFailure;
    private int failures;
    private PhoneNotice? openRequest;
    private PhoneRing? incoming;
    private PairedPc? paired;
    private Uri? preferred;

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
    /// <param name="journal">The journal of the phone, whose lines are sent to the PC while it is reached.</param>
    /// <param name="incomingCall">How the phone rings for a call from Jarvis (ADR 0032); none in a host without it.</param>
    /// <param name="unlock">The unlock prompt that approves an action during a call (ADR 0032, section 6); none in a host without it.</param>
    public SignalRPcLink(
        IPairedPcStore store,
        TimeProvider time,
        ILogger<SignalRPcLink> logger,
        IPhoneMicrophone microphone,
        IPhoneSpeaker speaker,
        IPhoneNotifications? notifications = null,
        IHostApplicationLifetime? lifetime = null,
        PhoneJournal? journal = null,
        IIncomingCall? incomingCall = null,
        IPhoneUnlock? unlock = null)
    {
        this.unlock = unlock;
        this.journal = journal;
        this.incomingCall = incomingCall;
        if (incomingCall is not null)
        {
            incomingCall.Answered += OnIncomingAnswered;
        }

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
    public Uri? Address => current?.Address;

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
    public PhoneRing? IncomingCall
    {
        get
        {
            lock (gate)
            {
                return incoming;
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
            var taken = await attempt.Connection.InvokeAsync<bool>(PhoneLinkContract.SubmitText, text, cancellationToken).ConfigureAwait(false);
            LogSent(PhoneLinkContract.SubmitText, taken ? "taken by the PC" : "refused by the PC (busy)");
            return taken;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogSendFailed(exception, PhoneLinkContract.SubmitText);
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

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var taken = await attempt.Connection.InvokeAsync<bool>(PhoneLinkContract.SubmitRecording, Blocks(wav), cancellationToken).ConfigureAwait(false);
            LogSent(PhoneLinkContract.SubmitRecording, $"{wav.Length} bytes in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms, {(taken ? "taken by the PC" : "refused by the PC (busy, too long or not a WAV: its log says which)")}");
            return taken;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogSendFailed(exception, PhoneLinkContract.SubmitRecording);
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
        catch (Exception exception)
        {
            // Any error, Android's own kinds included: the answer is said not sent, the request stays in the app.
            LogSendFailed(exception, PhoneLinkContract.AnswerConfirmation);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<PhoneCallLogPage?> GetCallLogAsync(int page, CancellationToken cancellationToken = default)
    {
        if (Status != PcLinkStatus.Connected || current is not { } attempt)
        {
            LogCallLogNotRead(page, Status);
            return null;
        }

        try
        {
            var read = await attempt.Connection.InvokeAsync<PhoneCallLogPage>(PhoneLinkContract.GetCallLog, page, cancellationToken).ConfigureAwait(false);
            LogCallLogRead(page, read.Calls.Count, read.More);
            return read;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogSendFailed(exception, PhoneLinkContract.GetCallLog);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<bool> AnswerIncomingCallAsync(Guid ring, bool accept, CancellationToken cancellationToken = default)
    {
        var method = accept ? PhoneLinkContract.AnswerCall : PhoneLinkContract.DeclineCall;
        var taken = false;
        if (Status == PcLinkStatus.Connected && current is { } attempt)
        {
            try
            {
                taken = await attempt.Connection.InvokeAsync<bool>(method, ring, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Any error, Android's own kinds included: the call is said not taken, and stops ringing here.
                LogSendFailed(exception, method);
            }
        }

        LogCallAnswer(ring, accept ? "accept" : "decline", taken, Status);
        Update(() =>
        {
            if (incoming?.Id == ring)
            {
                incoming = null;
            }
        });

        // Taken by this phone: the ringing becomes the call, and the call mode of ADR 0029 starts here. Otherwise
        // (declined, taken elsewhere, over, PC not reached) the phone stops ringing.
        try
        {
            if (accept && taken)
            {
                incomingCall?.Accept(ring);
            }
            else
            {
                incomingCall?.Stop(ring);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRingFailed(exception, ring);
        }

        if (accept && taken)
        {
            await StartCallAsync(cancellationToken).ConfigureAwait(false);
        }

        return taken;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        store.Changed -= OnPairedChanged;
        if (notifications is not null)
        {
            notifications.Answered -= OnNotificationAnswered;
        }

        if (incomingCall is not null)
        {
            incomingCall.Answered -= OnIncomingAnswered;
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
            LogSent(method, $"not sent, the link is {Status}");
            return false;
        }

        try
        {
            await attempt.Connection.InvokeAsync(method, cancellationToken).ConfigureAwait(false);
            LogSent(method, "sent");
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogSendFailed(exception, method);
            return false;
        }
    }

    /// <summary>A turn of the call listens to this phone: the microphone opens and streams until the PC says stop.</summary>
    private async Task ListenAsync(long turn)
    {
        await StopListeningAsync(0).ConfigureAwait(false);
        IPhoneCapture opened;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            opened = await microphone.StartAsync(stopping.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The PC would wait for sound that never comes: it is told to stop, and the screen says why. Any error of
            // the platform counts, not only the ones it names.
            var problem = exception is NativeUnavailableException native ? native.Availability : NativeAvailability.Unavailable(NativeReasons.NoDevice);
            LogMicrophoneUnavailable(exception, turn, problem.Reason);
            Update(() => MicrophoneProblem = problem);
            await SendAsync(PhoneLinkContract.Stop, CancellationToken.None).ConfigureAwait(false);
            return;
        }

        LogListening(turn, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);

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
        catch (Exception exception)
        {
            LogSendFailed(exception, PhoneLinkContract.StreamUtterance);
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
            try
            {
                await closing.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogMicrophoneCloseFailed(exception);
            }

            LogStoppedListening(turn);
            Update(() => Listening = false);
        }
    }

    /// <summary>A sentence of Jarvis: played, then the PC is told, so its voice queue goes on.</summary>
    private async Task PlayAsync(PhoneVoiceClip clip)
    {
        Update(() => Speaking = true);
        var played = false;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            played = await speaker.PlayAsync(clip, stopping.Token).ConfigureAwait(false);
            Update(() => SentencesPlayed++);
            LogPlayed(clip.Id, clip.Pcm.Length, clip.SampleRate, clip.Duration.TotalMilliseconds, played ? "played to the end" : "stopped", System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (OperationCanceledException)
        {
            // The link stops.
        }
#pragma warning disable CA1031 // Any error of the speaker: the PC must still be told, or it waits for the whole sentence.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogPlayFailed(exception, clip.Id, clip.Pcm.Length, clip.SampleRate);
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
            LogSendFailed(exception, PhoneLinkContract.VoicePlayed);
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
            var read = await store.ReadAsync(cancellationToken).ConfigureAwait(false);

            // The same PC with other addresses (one learned or typed, US4.11): the running link stays if its address is
            // still there; the next attempts take the new list.
            if (read is not null && current is { } running && running.Pc.Token == read.Token && read.Addresses.Contains(running.Address))
            {
                paired = read;
                LogAddresses(string.Join(", ", read.Addresses), running.Address);
                return;
            }

            await DropAsync().ConfigureAwait(false);
            if (read is not { } pc)
            {
                PhoneNotice? dropped;
                PhoneRing? ringing;
                lock (gate)
                {
                    Orb = PhoneOrbState.Initial;
                    exchanges = [];
                    Call = PhoneCallState.None;
                    dropped = openRequest;
                    openRequest = null;
                    ringing = incoming;
                    incoming = null;
                }

                if (ringing is not null)
                {
                    incomingCall?.Stop(ringing.Id);
                }

                if (dropped is not null)
                {
                    notifications?.Remove(dropped.Id);
                }

                LogNotPaired();
                SetStatus(PcLinkStatus.NotPaired);
                return;
            }

            (lastFailure, failures) = (null, 0);
            paired = pc;

            // The address that answered last is tried first; otherwise the order of the pairing (local network, then VPN).
            var address = preferred is { } known && pc.Addresses.Contains(known) ? known : pc.Address;
            LogReaching(pc.Name, address, pc.Fingerprint is null ? "none (plain HTTP, or kept at first use)" : pc.Fingerprint);
            if (pc.Addresses.Count > 1)
            {
                LogAddresses(string.Join(", ", pc.Addresses), address);
            }

            attempt = current = NewAttempt(pc, address);
            SetStatus(PcLinkStatus.Connecting);
        }
        finally
        {
            turn.Release();
        }

        await TryConnectAsync(attempt, cancellationToken).ConfigureAwait(false);
    }

    private Attempt NewAttempt(PairedPc pc, Uri address)
    {
        var pin = new PinnedCertificate(pc.Fingerprint);
        return new Attempt(Build(pc, address, pin), CancellationTokenSource.CreateLinkedTokenSource(stopping.Token), pin, pc, address);
    }

    private HubConnection Build(PairedPc pc, Uri address, PinnedCertificate pin)
    {
        var https = address.Scheme == Uri.UriSchemeHttps;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(address, PhoneLinkContract.HubPath), (HttpConnectionOptions http) =>
            {
                http.AccessTokenProvider = () => Task.FromResult<string?>(pc.Token);
                if (https)
                {
                    Pin(http, pin);
                }
            })
            .WithAutomaticReconnect(new LinkRetry(pc.Addresses.Count > 1))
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
        connection.On<long>(PhoneLinkContract.ListenNow, turn => _ = GuardAsync(PhoneLinkContract.ListenNow, () => ListenAsync(turn)));
        connection.On<long>(PhoneLinkContract.StopListening, turn => _ = GuardAsync(PhoneLinkContract.StopListening, () => StopListeningAsync(turn)));
        connection.On<PhoneVoiceClip>(PhoneLinkContract.PlayVoice, clip => _ = GuardAsync(PhoneLinkContract.PlayVoice, () => PlayAsync(clip)));
        connection.On(PhoneLinkContract.StopVoice, () =>
        {
            LogStopVoice();
            speaker.Stop();
        });
        connection.On<PhoneNotice>(PhoneLinkContract.Notify, notice => IfCurrent(connection, () => Notice(notice)));
        connection.On<Guid>(PhoneLinkContract.Withdraw, id => IfCurrent(connection, () => Withdraw(id)));
        connection.On<PhoneRing>(PhoneLinkContract.Ring, ring => IfCurrent(connection, () => RingHere(ring)));
        connection.On<Guid>(PhoneLinkContract.CancelRing, id => IfCurrent(connection, () => StopRinging(id)));
        connection.On<PhoneConfirmation>(PhoneLinkContract.ConfirmOnPhone, confirmation => _ = GuardAsync(PhoneLinkContract.ConfirmOnPhone, () => UnlockAsync(confirmation)));
        connection.Reconnecting += error =>
        {
            LogLinkLost(error, "trying again at once");
            return IfCurrent(connection, () => SetStatus(PcLinkStatus.Reconnecting));
        };
        connection.Reconnected += _ => current is { } attempt && attempt.Connection == connection ? RefreshAsync(attempt, CancellationToken.None) : Task.CompletedTask;
        connection.Closed += error =>
        {
            if (current is not { } attempt || attempt.Connection != connection)
            {
                return Task.CompletedTask;
            }

            // A PC that refuses the token closes the link right after it opens, without an error.
            LogLinkLost(error, error is null ? "closed by the PC: when this follows each connection, the PC refuses this phone (revoked, or paired with another PC), and its log says so" : "trying again later");
            return RetryLaterAsync(attempt);
        };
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
        catch (Exception) when (attempt.Stop.IsCancellationRequested)
        {
            // Dropped for another PC, or the page is gone.
        }
#pragma warning disable CA1031 // Whatever the platform raises (Android has its own errors), the phone tries again: an error that escaped here would stop the retries for good.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            NoteConnectFailed(attempt, exception);
            await RetryLaterAsync(attempt).ConfigureAwait(false);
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
                if (await NextAddressAsync(attempt, token).ConfigureAwait(false) is { } next)
                {
                    // The failed attempt and its token are gone: the next one has its own.
                    await TryConnectAsync(next, next.Stop.Token).ConfigureAwait(false);
                }
                else if (attempt.Connection.State == HubConnectionState.Disconnected)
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

    // US4.11: a PC with more than one address is tried on the next one, in turn, after each failure (the local network
    // at home, the VPN away). The certificate is the same on every address: the pin holds.
    private async Task<Attempt?> NextAddressAsync(Attempt failed, CancellationToken cancellationToken)
    {
        if (paired is not { } pc || pc.Token != failed.Pc.Token || pc.Addresses.Count < 2)
        {
            return null;
        }

        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (current != failed)
            {
                return null;
            }

            var addresses = pc.Addresses;
            var index = addresses.ToList().IndexOf(failed.Address);
            var address = addresses[(index + 1) % addresses.Count];
            await DropAsync().ConfigureAwait(false);
            LogNextAddress(failed.Address, address, addresses.Count);
            var next = current = NewAttempt(pc, address);
            return next;
        }
        finally
        {
            turn.Release();
        }
    }

    // The PC says its addresses now (US4.11): the ones the phone does not know are kept, so a VPN started after the
    // pairing is tried when the local network is gone.
    // The pairing is read again from the store under the turn, not taken from the link's own copy: the snapshot arrives
    // after the link says "connected", and a pairing forgotten (or replaced) in between must not be saved back.
    private async Task LearnAddressesAsync(Attempt attempt, IReadOnlyList<Uri>? said)
    {
        if (said is null || said.Count == 0)
        {
            return;
        }

        await turn.WaitAsync(stopping.Token).ConfigureAwait(false);
        try
        {
            if (current != attempt || await store.ReadAsync(stopping.Token).ConfigureAwait(false) is not { } pc || pc.Token != attempt.Pc.Token)
            {
                return;
            }

            var more = pc.With(said);
            if (!ReferenceEquals(more, pc))
            {
                LogLearned(string.Join(", ", said.Where(address => !pc.Addresses.Contains(address))));
                await store.SaveAsync(more, stopping.Token).ConfigureAwait(false);
            }
        }
        finally
        {
            turn.Release();
        }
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

        LogConnected(attempt.Connection.ConnectionId, attempt.Pin.Describe(), snapshot.Exchanges.Count, failures);
        LogNoticesReady(snapshot.OpenRequest is not null);
        (lastFailure, failures) = (null, 0);
        if (preferred != attempt.Address)
        {
            preferred = attempt.Address;
            LogAddressInUse(attempt.Address);
        }

        Changed?.Invoke();
        _ = GuardAsync(PhoneLinkContract.GetSnapshot, () => LearnAddressesAsync(attempt, snapshot.Addresses));
        _ = GuardAsync(PhoneLinkContract.ReportLog, () => ReportJournalAsync(attempt));
    }

    // The same failure every three seconds would bury the rest of the journal: it is written in full the first time
    // and when it changes, then once in twenty.
    private void NoteConnectFailed(Attempt attempt, Exception exception)
    {
        var hint = attempt.Pin.Refused ? attempt.Pin.Describe() : PcLinkProblems.Hint(exception);
        var failure = $"{exception.GetType().Name}: {exception.Message} | {hint}";
        failures++;
        if (failure != lastFailure)
        {
            lastFailure = failure;
            LogConnectFailed(exception, failures, hint, attempt.Pin.Describe());
        }
        else if (failures % 20 == 0)
        {
            LogStillUnreachable(failures, hint);
        }
    }

    // The lines of the journal go to the PC while it is reached, so that its log file tells both sides. What fails
    // here is not logged above the debug level: a line about a line that could not be sent would feed itself.
    private async Task ReportJournalAsync(Attempt attempt)
    {
        if (journal is null || Interlocked.Exchange(ref attempt.Reporting, 1) == 1)
        {
            return;
        }

        try
        {
            var token = attempt.Stop.Token;
            while (!token.IsCancellationRequested && attempt.Connection.State == HubConnectionState.Connected)
            {
                var (lines, last) = journal.After(attempt.Reported, PhoneLinkContract.MostLogLines, PhoneLinkContract.LongestLogLine, PhoneLinkContract.LogBatchCharacters);
                if (lines.Count == 0)
                {
                    await Task.Delay(JournalStep, time, token).ConfigureAwait(false);
                    continue;
                }

                await attempt.Connection.SendAsync(PhoneLinkContract.ReportLog, lines, token).ConfigureAwait(false);
                attempt.Reported = last;
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or InvalidOperationException or IOException or HubException)
        {
            // The link is gone: the next connection goes on from the last line sent.
        }
        finally
        {
            Interlocked.Exchange(ref attempt.Reporting, 0);
        }
    }

    // A handler of the hub returns at once and nobody waits for what it started: an error there would vanish.
    private async Task GuardAsync(string what, Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The link stops.
        }
#pragma warning disable CA1031
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogHandlerFailed(exception, what);
        }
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

    // ADR 0032, section 6: during a call, an action is approved by unlocking the phone. One attempt per prompt; after a
    // failure the prompt comes back while the call goes on here (the PC ends the call after three).
    private async Task UnlockAsync(PhoneConfirmation confirmation)
    {
        lock (unlockGate)
        {
            if (unlocking == confirmation.Id)
            {
                return;
            }

            unlocking = confirmation.Id;
        }

        try
        {
            while (true)
            {
                var result = unlock is null
                    ? PhoneUnlockResult.Unavailable
                    : await unlock.UnlockAsync(confirmation, stopping.Token).ConfigureAwait(false);
                var taken = false;
                if (Status == PcLinkStatus.Connected && current is { } attempt)
                {
                    taken = await attempt.Connection.InvokeAsync<bool>(PhoneLinkContract.ConfirmResult, confirmation.Id, result, stopping.Token).ConfigureAwait(false);
                }

                LogUnlock(confirmation.Id, result, taken);
                if (result != PhoneUnlockResult.Failed || !taken || !Call.Active || !Call.OnThisPhone)
                {
                    return;
                }
            }
        }
        finally
        {
            lock (unlockGate)
            {
                if (unlocking == confirmation.Id)
                {
                    unlocking = null;
                }
            }
        }
    }

    // Jarvis calls (ADR 0032, section 2): the screen shows the call and the phone rings.
    private void RingHere(PhoneRing ring)
    {
        LogRing(ring.Id, ring.Request, ring.Critical);
        Update(() => incoming = ring);
        try
        {
            incomingCall?.Ring(ring);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRingFailed(exception, ring.Id);
        }
    }

    // Taken on another phone, request closed, or rung too long: the phone stops ringing.
    private void StopRinging(Guid id)
    {
        LogRingCancelled(id);
        Update(() =>
        {
            if (incoming?.Id == id)
            {
                incoming = null;
            }
        });

        try
        {
            incomingCall?.Stop(id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRingFailed(exception, id);
        }
    }

    // "Accept" or "Decline" on the ringing screen of Android, the car or a headset.
    private void OnIncomingAnswered(Guid ring, bool accept) => _ = Task.Run(async () =>
    {
        try
        {
            await AnswerIncomingCallAsync(ring, accept, stopping.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The link stops.
        }
    });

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
        catch (Exception exception)
        {
            LogSendFailed(exception, PhoneLinkContract.GetSnapshot);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The phone is paired with no PC: the pairing screen shows.")]
    private partial void LogNotPaired();

    [LoggerMessage(Level = LogLevel.Information, Message = "Notices: the PC is reached (a request is open: {RequestOpen})")]
    private partial void LogNoticesReady(bool requestOpen);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notices: {Id} received ({Kind}, critical: {Critical})")]
    private partial void LogNotice(Guid id, PhoneNoticeKind kind, bool critical);

    [LoggerMessage(Level = LogLevel.Information, Message = "Calls: Jarvis calls ({Ring}, request {Request}, critical: {Critical}); the phone rings")]
    private partial void LogRing(Guid ring, Guid request, bool critical);

    [LoggerMessage(Level = LogLevel.Information, Message = "Link: unlock prompt for {Request} ended {Result}; taken by the PC: {Taken}")]
    private partial void LogUnlock(Guid request, PhoneUnlockResult result, bool taken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Calls: {Ring} stops ringing (taken elsewhere, closed or over)")]
    private partial void LogRingCancelled(Guid ring);

    [LoggerMessage(Level = LogLevel.Information, Message = "Calls: {Answer} for {Ring} sent; taken by the PC: {Taken}; the link is {Status}")]
    private partial void LogCallAnswer(Guid ring, string answer, bool taken, PcLinkStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Calls: the phone could not ring or stop ringing for {Ring}")]
    private partial void LogRingFailed(Exception exception, Guid ring);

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

    [LoggerMessage(Level = LogLevel.Information, Message = "Calls: call log page {Page} not read, the link is {Status}")]
    private partial void LogCallLogNotRead(int page, PcLinkStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Calls: call log page {Page} read, {Count} call(s), more: {More}")]
    private partial void LogCallLogRead(int page, int count, bool more);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notices: the answer from the notification for {Id} (approved: {Approved}) was not taken; the request stays in the app")]
    private partial void LogNotificationAnswerRefused(Guid id, bool approved);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reaching the PC « {Name} » at {Address}; pinned certificate SHA-256: {Fingerprint}.")]
    private partial void LogReaching(string name, Uri address, string fingerprint);

    [LoggerMessage(Level = LogLevel.Information, Message = "Addresses of the PC, in order: {Addresses}; trying {Address}.")]
    private partial void LogAddresses(string addresses, Uri address);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Failed} does not answer; next address: {Next} (of {Count}).")]
    private partial void LogNextAddress(Uri failed, Uri next, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC is reached at {Address}; it is tried first from now on.")]
    private partial void LogAddressInUse(Uri address);

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC said new addresses, kept for later: {Addresses}.")]
    private partial void LogLearned(string addresses);

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC is reached (link {Connection}); {Certificate}; {Exchanges} exchange(s) received; {Failures} failed attempt(s) before.")]
    private partial void LogConnected(string? connection, string certificate, int exchanges, int failures);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The PC was not reached (attempt {Attempt}): {Hint}; {Certificate}. Trying again every few seconds.")]
    private partial void LogConnectFailed(Exception exception, int attempt, string hint, string certificate);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The PC is still not reached after {Attempts} attempts, same cause: {Hint}.")]
    private partial void LogStillUnreachable(int attempts, string hint);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The link to the PC was lost: {Next}.")]
    private partial void LogLinkLost(Exception? exception, string next);

    [LoggerMessage(Level = LogLevel.Information, Message = "Turn {Turn} listens to this phone: the microphone opened in {Elapsed:F0} ms and streams to the PC.")]
    private partial void LogListening(long turn, double elapsed);

    [LoggerMessage(Level = LogLevel.Information, Message = "The microphone is closed (asked for turn {Turn}; 0 means any turn).")]
    private partial void LogStoppedListening(long turn);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The microphone could not open for turn {Turn}: {Reason}. The PC is told to stop listening.")]
    private partial void LogMicrophoneUnavailable(Exception exception, long turn, string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The microphone did not close cleanly.")]
    private partial void LogMicrophoneCloseFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sentence {Clip}: {Bytes} bytes of PCM at {SampleRate} Hz ({Length:F0} ms), {Outcome} after {Elapsed:F0} ms.")]
    private partial void LogPlayed(Guid clip, int bytes, int sampleRate, double length, string outcome, double elapsed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sentence {Clip} could not be played ({Bytes} bytes of PCM at {SampleRate} Hz).")]
    private partial void LogPlayFailed(Exception exception, Guid clip, int bytes, int sampleRate);

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC asked to stop the voice.")]
    private partial void LogStopVoice();

    [LoggerMessage(Level = LogLevel.Information, Message = "{Method}: {Outcome}.")]
    private partial void LogSent(string method, string outcome);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Method} could not be sent to the PC.")]
    private partial void LogSendFailed(Exception exception, string method);

    [LoggerMessage(Level = LogLevel.Error, Message = "What the phone does on {Method} failed.")]
    private partial void LogHandlerFailed(Exception exception, string method);

    /// <summary>How often the new lines of the journal are sent to the PC.</summary>
    private static readonly TimeSpan JournalStep = TimeSpan.FromSeconds(2);

    /// <summary>The connection to one paired PC, what stops its retries, and the check of its certificate.</summary>
    private sealed class Attempt(HubConnection connection, CancellationTokenSource stop, PinnedCertificate pin, PairedPc pc, Uri address)
    {
        public PairedPc Pc { get; } = pc;

        public Uri Address { get; } = address;

        /// <summary>The number of the last line of the journal the PC received over this connection.</summary>
        public long Reported;

        /// <summary>1 while the lines of the journal are being sent.</summary>
        public int Reporting;

        public HubConnection Connection { get; } = connection;

        public CancellationTokenSource Stop { get; } = stop;

        public PinnedCertificate Pin { get; } = pin;
    }

    /// <summary>
    /// Tries again every few seconds: forever on a PC with one address (US4.12); a few times on a PC with more, before
    /// the link closes and the next address is tried (US4.11).
    /// </summary>
    private sealed class LinkRetry(bool otherAddresses) : IRetryPolicy
    {
        /// <summary>The tries on the same address before the next one.</summary>
        private const int SameAddressTries = 3;

        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            otherAddresses && retryContext.PreviousRetryCount >= SameAddressTries ? null
            : retryContext.PreviousRetryCount == 0 ? TimeSpan.Zero : RetryDelay;
    }
}
