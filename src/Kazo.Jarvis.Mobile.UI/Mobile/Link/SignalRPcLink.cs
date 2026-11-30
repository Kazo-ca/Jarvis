using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// The link to the PC over SignalR (ADR 0028, section 3). It keeps trying while the PC is unreachable (US4.12): a
/// lost link comes back by itself, and a first attempt that fails is tried again after <see cref="RetryDelay"/>.
/// </summary>
public sealed partial class SignalRPcLink : IPcLink, IAsyncDisposable
{
    /// <summary>The wait between two attempts while the PC does not answer.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private readonly HubConnection connection;
    private readonly TimeProvider time;
    private readonly ILogger<SignalRPcLink> logger;
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stopping = new();
    private List<PhoneExchange> exchanges = [];
    private int started;

    /// <summary>Creates the link; nothing is sent before <see cref="StartAsync"/>.</summary>
    /// <param name="options">Where the PC is.</param>
    /// <param name="time">The clock of the retries.</param>
    /// <param name="logger">Logs the failed attempts.</param>
    /// <param name="lifetime">
    /// The life of the host, when it has one (the Web host): the link stops when the host stops, so that a phone page
    /// kept by a disconnected circuit does not hold the hub open and delay the shutdown. The MAUI host has none.
    /// </param>
    public SignalRPcLink(PcLinkOptions options, TimeProvider time, ILogger<SignalRPcLink> logger, IHostApplicationLifetime? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.time = time;
        this.logger = logger;

        var hub = new Uri(options.Address, PhoneLinkContract.HubPath);
        connection = new HubConnectionBuilder()
            .WithUrl(hub, http => http.AccessTokenProvider = () => Task.FromResult<string?>(options.Token))
            .WithAutomaticReconnect(new ForeverRetry())
            .Build();

        connection.On<PhoneOrbState>(PhoneLinkContract.OrbChanged, orb => Update(() => Orb = orb));
        connection.On<PhoneExchange>(PhoneLinkContract.Answered, exchange => Update(() => exchanges = [.. exchanges, exchange]));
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
    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        await connection.DisposeAsync().ConfigureAwait(false);
        stopping.Dispose();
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "A text could not be sent to the PC.")]
    private partial void LogSendFailed(Exception exception);

    /// <summary>Tries again every few seconds, forever: the phone waits for its PC (US4.12).</summary>
    private sealed class ForeverRetry : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            retryContext.PreviousRetryCount == 0 ? TimeSpan.Zero : RetryDelay;
    }
}
