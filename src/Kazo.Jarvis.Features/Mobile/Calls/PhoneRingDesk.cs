using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Features.Mobile.Calls;

/// <summary>
/// The call desk of the PC (ADR 0032, sections 1, 3, 4 and 5). It follows the open request and, once the request was
/// notified to the phones (<see cref="PhoneNoticeSent"/>), waits for the delay of <see cref="PhoneCallOptions"/>. If the
/// request is still open then, outside the quiet time and with no call going on, it raises <see cref="Ringing"/>: the hub
/// of <c>Kazo.Jarvis.Mobile.Server</c> rings every reached phone and says which. The first phone to accept takes the call
/// (<see cref="AnswerAsync"/>), a decline ends it (<see cref="DeclineAsync"/>), and after <see cref="PhoneLinkContract.RingTime"/>
/// it is missed. One call per request unless the settings allow retries; a request closed elsewhere stops the ringing.
/// </summary>
public sealed partial class PhoneRingDesk : IEventHandler<PhoneNoticeSent>, IEventHandler<CallStateChanged>, IDisposable
{
    /// <summary>How often the desk checks whether a call is due or a ringing is over.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(5);

    private readonly TimeProvider time;
    private readonly IMessageBus bus;
    private readonly IOpenConfirmations? confirmations;
    private readonly IQuietTime? quiet;
    private readonly ISettingsStore? settings;
    private readonly ILogger logger;
    private readonly ITimer ticker;
    private readonly Lock gate = new();
    private readonly SemaphoreSlim checking = new(1, 1);

    // The request followed, from its notification to its last call.
    private OpenConfirmation? request;
    private DateTimeOffset? due;
    private int attempts;
    private (PhoneRing Ring, DateTimeOffset Until, int Attempt)? ringing;
    private bool callActive;

    /// <summary>Creates the desk and starts its clock.</summary>
    /// <param name="time">The clock, for the delays and the ringing.</param>
    /// <param name="bus">Where the calls are told (<see cref="CallRingStarted"/>, <see cref="CallAnswered"/>, …).</param>
    /// <param name="confirmations">The open request; none in a host without confirmations, which then never rings.</param>
    /// <param name="quiet">The quiet time of Jarvis; without it, never quiet.</param>
    /// <param name="settings">The delays and the retries; without them the defaults.</param>
    /// <param name="logger">Logs every decision: due, rung, not rung and why, answered, declined, missed, stopped.</param>
    public PhoneRingDesk(
        TimeProvider time,
        IMessageBus bus,
        IOpenConfirmations? confirmations = null,
        IQuietTime? quiet = null,
        ISettingsStore? settings = null,
        ILogger<PhoneRingDesk>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(bus);
        this.time = time;
        this.bus = bus;
        this.confirmations = confirmations;
        this.quiet = quiet;
        this.settings = settings;
        this.logger = logger ?? NullLogger<PhoneRingDesk>.Instance;
        if (confirmations is not null)
        {
            confirmations.Changed += OnConfirmationsChanged;
        }

        ticker = time.CreateTimer(_ => _ = CheckAsync(), null, CheckEvery, CheckEvery);
    }

    /// <summary>
    /// Raised to ring the phones. The handler rings every paired phone it reaches and returns their identities
    /// (<see cref="PhoneIdentity.Id"/>); none means nothing rang.
    /// </summary>
    public event Func<PhoneRing, Task<IReadOnlyList<string>>>? Ringing;

    /// <summary>
    /// Raised to stop the ringing: the identity of the call, and the phone that answered or declined it (which needs no
    /// <see cref="PhoneLinkContract.CancelRing"/>), or <see langword="null"/> to stop every phone.
    /// </summary>
    public event Func<Guid, string?, Task>? RingCancelled;

    /// <summary>The call ringing now, or <see langword="null"/>.</summary>
    public PhoneRing? Current
    {
        get
        {
            lock (gate)
            {
                return ringing?.Ring;
            }
        }
    }

    /// <summary>When the next call of the followed request is due, or <see langword="null"/> when none is.</summary>
    public DateTimeOffset? Due
    {
        get
        {
            lock (gate)
            {
                return due;
            }
        }
    }

    /// <summary>
    /// Brings the due call to now, as if the delay were over. For a host that simulates the time passing (the Web test
    /// host), whose clock cannot be moved; nothing when no call is due.
    /// </summary>
    public void CallNow()
    {
        lock (gate)
        {
            if (due is not null)
            {
                due = time.GetUtcNow();
            }
        }
    }

    /// <inheritdoc />
    public ValueTask HandleAsync(PhoneNoticeSent message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Kind != PhoneNoticeKind.Interaction)
        {
            return ValueTask.CompletedTask;
        }

        if (confirmations?.Current is not { } open || open.Id != message.Id)
        {
            LogNotOpen(message.Id);
            return ValueTask.CompletedTask;
        }

        var options = Options();
        lock (gate)
        {
            // The same request notified again (the link came back): its delay is not restarted.
            if (request?.Id == open.Id)
            {
                return ValueTask.CompletedTask;
            }

            request = open;
            attempts = 0;
            due = options.Enabled ? time.GetUtcNow() + options.Delay : null;
        }

        if (options.Enabled)
        {
            LogDue(open.Id, options.Delay);
        }
        else
        {
            LogCallsOff(open.Id);
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask HandleAsync(CallStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (gate)
        {
            callActive = message.Active;
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>"Accept" from a phone (ADR 0032, section 2): the first one takes the call, the others stop ringing.</summary>
    /// <param name="ring">The call shown on the phone.</param>
    /// <param name="phone">The phone (<see cref="PhoneIdentity.Id"/>).</param>
    /// <returns>Whether this phone took the call; <see langword="false"/> when another one did or it is over.</returns>
    public async Task<bool> AnswerAsync(Guid ring, string phone)
    {
        var taken = Take(ring);
        LogAnswer(ring, phone, taken is not null);
        if (taken is not { } call)
        {
            return false;
        }

        await CancelRingAsync(ring, phone).ConfigureAwait(false);
        await bus.PublishAsync(new CallAnswered(ring, call.Request, phone)).ConfigureAwait(false);
        return true;
    }

    /// <summary>"Decline" from a phone (ADR 0032, section 2): every phone stops, no retry; the request stays open.</summary>
    /// <param name="ring">The call shown on the phone.</param>
    /// <param name="phone">The phone (<see cref="PhoneIdentity.Id"/>).</param>
    /// <returns>Whether the call was still ringing.</returns>
    public async Task<bool> DeclineAsync(Guid ring, string phone)
    {
        var taken = Take(ring);
        LogDecline(ring, phone, taken is not null);
        if (taken is not { } call)
        {
            return false;
        }

        await CancelRingAsync(ring, phone).ConfigureAwait(false);
        await bus.PublishAsync(new CallDeclined(ring, call.Request, phone)).ConfigureAwait(false);
        return true;
    }

    /// <summary>Rings what is due and ends what rang too long: called by the clock. Public for the tests.</summary>
    /// <returns>When it is done.</returns>
    public async Task CheckAsync()
    {
        await checking.WaitAsync().ConfigureAwait(false);
        try
        {
            await EndRingingIfOverAsync().ConfigureAwait(false);
            await RingIfDueAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCheckFailed(exception);
        }
        finally
        {
            checking.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (confirmations is not null)
        {
            confirmations.Changed -= OnConfirmationsChanged;
        }

        ticker.Dispose();
        checking.Dispose();
    }

    private async Task EndRingingIfOverAsync()
    {
        (PhoneRing Ring, DateTimeOffset Until, int Attempt) over;
        lock (gate)
        {
            if (ringing is not { } call || time.GetUtcNow() < call.Until)
            {
                return;
            }

            over = call;
            ringing = null;
        }

        LogMissed(over.Ring.Id, over.Ring.Request, over.Attempt);
        await CancelRingAsync(over.Ring.Id, null).ConfigureAwait(false);
        await bus.PublishAsync(new CallMissed(over.Ring.Id, over.Ring.Request, CallMissReason.NoAnswer, over.Attempt)).ConfigureAwait(false);
        PlanRetry(over.Ring.Request);
    }

    private async Task RingIfDueAsync()
    {
        OpenConfirmation open;
        bool inCall;
        lock (gate)
        {
            if (due is not { } at || time.GetUtcNow() < at || request is null || ringing is not null)
            {
                return;
            }

            due = null;
            open = request;
            inCall = callActive;
        }

        if (confirmations?.Current?.Id != open.Id)
        {
            Forget(open.Id);
            return;
        }

        // ADR 0032, section 4: no call during the quiet time; the request stays a notification. Provisional: the call
        // that fell in the quiet time is not made later, so nothing rings when the quiet hours end.
        if (quiet?.IsQuiet == true)
        {
            LogQuiet(open.Id);
            return;
        }

        // ADR 0032, section 3: a phone (or the PC) already in a call with Jarvis does not ring; the call states the
        // request at its next rest (work item stage5/4).
        if (inCall)
        {
            LogInCall(open.Id);
            return;
        }

        int attempt;
        lock (gate)
        {
            attempt = ++attempts;
        }

        var ring = new PhoneRing(Guid.NewGuid(), open.Id, open.Request.Requester.Name, open.Summary, open.Request.Class == ActionClass.Critical);
        IReadOnlyList<string> phones = Ringing is { } handler ? await handler(ring).ConfigureAwait(false) : [];
        if (phones.Count == 0)
        {
            LogUnreachable(open.Id, attempt);
            await bus.PublishAsync(new CallMissed(ring.Id, open.Id, CallMissReason.Unreachable, attempt)).ConfigureAwait(false);
            PlanRetry(open.Id);
            return;
        }

        bool closedMeanwhile;
        lock (gate)
        {
            closedMeanwhile = request?.Id != open.Id;
            if (!closedMeanwhile)
            {
                ringing = (ring, time.GetUtcNow() + PhoneLinkContract.RingTime, attempt);
            }
        }

        if (closedMeanwhile)
        {
            await CancelRingAsync(ring.Id, null).ConfigureAwait(false);
            return;
        }

        LogRinging(ring.Id, open.Id, string.Join(", ", phones), attempt);
        await bus.PublishAsync(new CallRingStarted(ring.Id, open.Id, phones, attempt)).ConfigureAwait(false);
    }

    // ADR 0032, section 5: one call per request (Benoit's answer), unless the settings allow retries.
    private void PlanRetry(Guid id)
    {
        var options = Options();
        DateTimeOffset? next;
        lock (gate)
        {
            if (request?.Id != id)
            {
                return;
            }

            next = options.Enabled && attempts <= options.Retries ? time.GetUtcNow() + options.RetryDelay : null;
            due = next;
        }

        if (next is null)
        {
            LogNoMoreCalls(id);
        }
        else
        {
            LogRetry(id, options.RetryDelay);
        }
    }

    // Answered or declined: the call ends here and the request gets no other call.
    private PhoneRing? Take(Guid ring)
    {
        lock (gate)
        {
            if (ringing is not { } call || call.Ring.Id != ring)
            {
                return null;
            }

            ringing = null;
            due = null;
            return call.Ring;
        }
    }

    private void Forget(Guid id)
    {
        lock (gate)
        {
            if (request?.Id == id)
            {
                request = null;
                due = null;
            }
        }
    }

    private void OnConfirmationsChanged() => _ = StopIfClosedAsync();

    // ADR 0032, section 5: a request closed elsewhere (PC, notification) stops the ringing and the calls at once.
    private async Task StopIfClosedAsync()
    {
        try
        {
            var current = confirmations?.Current?.Id;
            (PhoneRing Ring, DateTimeOffset Until, int Attempt)? stopped;
            Guid closed;
            lock (gate)
            {
                if (request is not { } followed || followed.Id == current)
                {
                    return;
                }

                closed = followed.Id;
                stopped = ringing;
                request = null;
                due = null;
                ringing = null;
            }

            LogClosed(closed, stopped is not null);
            if (stopped is { } call)
            {
                await CancelRingAsync(call.Ring.Id, null).ConfigureAwait(false);
                await bus.PublishAsync(new CallMissed(call.Ring.Id, closed, CallMissReason.RequestClosed, call.Attempt)).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCheckFailed(exception);
        }
    }

    private async Task CancelRingAsync(Guid ring, string? except)
    {
        if (RingCancelled is { } cancelled)
        {
            await cancelled(ring, except).ConfigureAwait(false);
        }
    }

    private PhoneCallOptions Options() => settings?.Read(PhoneCallOptions.Section) ?? new PhoneCallOptions();

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} notified; the phones ring in {Delay} if it is still open")]
    private partial void LogDue(Guid id, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} notified; calls are turned off in the settings, it stays a notification")]
    private partial void LogCallsOff(Guid id);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Phone calls: notice {Id} is not the open request; no call")]
    private partial void LogNotOpen(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} is due but it is the quiet time; no call, it stays a notification")]
    private partial void LogQuiet(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} is due but a call with Jarvis goes on; no ringing")]
    private partial void LogInCall(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: ringing {Ring} for request {Id} on {Phones} (call {Attempt})")]
    private partial void LogRinging(Guid ring, Guid id, string phones, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} is due but no paired phone reaches the PC (call {Attempt}): unreachable")]
    private partial void LogUnreachable(Guid id, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: {Ring} for request {Id} rang without answer (call {Attempt}): missed")]
    private partial void LogMissed(Guid ring, Guid id, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} gets no other call; it stays a notification")]
    private partial void LogNoMoreCalls(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} is called again in {Delay}")]
    private partial void LogRetry(Guid id, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: {Ring} accepted by {Phone}; taken: {Taken}")]
    private partial void LogAnswer(Guid ring, string phone, bool taken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: {Ring} declined by {Phone}; was ringing: {Taken}")]
    private partial void LogDecline(Guid ring, string phone, bool taken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone calls: request {Id} closed elsewhere; ringing stopped: {Stopped}")]
    private partial void LogClosed(Guid id, bool stopped);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Phone calls: check failed")]
    private partial void LogCheckFailed(Exception exception);
}
