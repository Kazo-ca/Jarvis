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
/// </summary>
public sealed partial class SignalRPcLink : IPcLink, IAsyncDisposable
{
    /// <summary>The wait between two attempts while the PC does not answer.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private readonly IPairedPcStore store;
    private readonly TimeProvider time;
    private readonly ILogger<SignalRPcLink> logger;
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stopping = new();
    private readonly SemaphoreSlim turn = new(1, 1);
    private Attempt? current;
    private List<PhoneExchange> exchanges = [];
    private int started;

    /// <summary>Creates the link; nothing is sent before <see cref="StartAsync"/>.</summary>
    /// <param name="store">The PC the phone is paired with.</param>
    /// <param name="time">The clock of the retries.</param>
    /// <param name="logger">Logs the failed attempts.</param>
    /// <param name="lifetime">
    /// The life of the host, when it has one (the Web host): the link stops when the host stops, so that a phone page
    /// kept by a disconnected circuit does not hold the hub open and delay the shutdown. The MAUI host has none.
    /// </param>
    public SignalRPcLink(IPairedPcStore store, TimeProvider time, ILogger<SignalRPcLink> logger, IHostApplicationLifetime? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        this.store = store;
        this.time = time;
        this.logger = logger;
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
    public async ValueTask DisposeAsync()
    {
        store.Changed -= OnPairedChanged;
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
                lock (gate)
                {
                    Orb = PhoneOrbState.Initial;
                    exchanges = [];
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

        connection.On<PhoneOrbState>(PhoneLinkContract.OrbChanged, orb => Update(() => Orb = orb));
        connection.On<PhoneExchange>(PhoneLinkContract.Answered, exchange => Update(() => exchanges = [.. exchanges, exchange]));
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

        lock (gate)
        {
            Orb = snapshot.Orb;
            exchanges = [.. snapshot.Exchanges];
            Status = PcLinkStatus.Connected;
        }

        Changed?.Invoke();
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC was not reached; trying again later.")]
    private partial void LogConnectFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A text could not be sent to the PC.")]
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
