using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Features.Mobile.Calls;

/// <summary>
/// The call log (ADR 0032, section 7; US5.8). It listens to the calls of the ring desk (<see cref="CallRingStarted"/>,
/// <see cref="CallAnswered"/>, <see cref="CallDeclined"/>, <see cref="CallMissed"/>) and to the calls the user starts from
/// a phone (<see cref="CallStateChanged"/>), and writes one <see cref="CallRecord"/> per call in <c>Mobile.Calls</c>.
/// Each line can be erased, or the whole log; lines older than <see cref="KeptFor"/> are erased at start-up and every day.
/// </summary>
public sealed partial class PhoneCallLog :
    IEventHandler<CallRingStarted>,
    IEventHandler<CallAnswered>,
    IEventHandler<CallDeclined>,
    IEventHandler<CallMissed>,
    IEventHandler<CallStateChanged>,
    IHostedService,
    IDisposable
{
    /// <summary>The collection of the calls.</summary>
    public const string Collection = "Mobile.Calls";

    /// <summary>How long a call stays in the log. Provisional (ADR 0032, section 7).</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(90);

    /// <summary>How often the old calls are erased while Jarvis runs.</summary>
    public static readonly TimeSpan PurgeEvery = TimeSpan.FromDays(1);

    private readonly IDocumentStore store;
    private readonly TimeProvider time;
    private readonly IOpenConfirmations? confirmations;
    private readonly Func<IPairedPhones?> phones;
    private readonly ILogger logger;
    private readonly Lock gate = new();
    private readonly Dictionary<Guid, CallRecord> ringing = [];
    private ITimer? purger;

    // The call from Jarvis a phone took, until its end is seen: its line is written at once, then again with its length.
    private (DocumentId Id, CallRecord Record, bool Talking)? answered;

    // The call the user started from a phone, written when it ends.
    private CallRecord? userCall;

    /// <summary>Creates the log.</summary>
    /// <param name="store">The document store.</param>
    /// <param name="time">The clock.</param>
    /// <param name="confirmations">The open request, whose summary the line keeps; none in a host without confirmations.</param>
    /// <param name="phones">The paired phones, whose names the line keeps; without them, no name.</param>
    /// <param name="logger">Logs every line written or erased, never the summary of a request.</param>
    public PhoneCallLog(
        IDocumentStore store,
        TimeProvider time,
        IOpenConfirmations? confirmations = null,
        IPairedPhones? phones = null,
        ILogger<PhoneCallLog>? logger = null)
        : this(store, time, confirmations, () => phones, logger)
    {
    }

    /// <summary>Creates the log, finding the paired phones only when a call needs a name.</summary>
    /// <param name="store">The document store.</param>
    /// <param name="time">The clock.</param>
    /// <param name="confirmations">The open request, whose summary the line keeps; none in a host without confirmations.</param>
    /// <param name="phones">
    /// Finds the paired phones. Late, because they need the vault, which the log needs nowhere else: the daily purge
    /// starts with the host even where no vault is registered.
    /// </param>
    /// <param name="logger">Logs every line written or erased, never the summary of a request.</param>
    public PhoneCallLog(
        IDocumentStore store,
        TimeProvider time,
        IOpenConfirmations? confirmations,
        Func<IPairedPhones?> phones,
        ILogger<PhoneCallLog>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(phones);
        this.store = store;
        this.time = time;
        this.confirmations = confirmations;
        this.phones = phones;
        this.logger = logger ?? NullLogger<PhoneCallLog>.Instance;
    }

    /// <summary>Raised after a line is written or erased. May come from any thread.</summary>
    public event Action? Changed;

    /// <inheritdoc />
    public ValueTask HandleAsync(CallRingStarted message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var record = FromJarvis(message.Ring, message.Request, message.Attempt) with
        {
            Rang = [.. message.Phones.Select(NameOrId)],
        };

        lock (gate)
        {
            ringing[message.Ring] = record;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallAnswered message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var record = Rung(message.Ring, message.Request, 1) with
        {
            Outcome = CallOutcome.Answered,
            PhoneId = message.Phone,
            Phone = NameOrId(message.Phone),
            TalkFrom = time.GetUtcNow(),
        };

        if (await AddAsync(record, cancellationToken).ConfigureAwait(false) is { } id)
        {
            lock (gate)
            {
                answered = (id, record, false);
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallDeclined message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var record = Rung(message.Ring, message.Request, 1) with
        {
            Outcome = CallOutcome.Declined,
            PhoneId = message.Phone,
            Phone = NameOrId(message.Phone),
        };

        await AddAsync(record, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallMissed message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // Unreachable: nothing rang, so no CallRingStarted came before; the request is still the open one.
        var record = Rung(message.Ring, message.Request, message.Attempt) with
        {
            Outcome = message.Reason == CallMissReason.Unreachable ? CallOutcome.Unreachable : CallOutcome.Missed,
            MissReason = message.Reason,
        };

        await AddAsync(record, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var now = time.GetUtcNow();
        (DocumentId Id, CallRecord Record)? jarvisEnded = null;
        CallRecord? userEnded = null;
        lock (gate)
        {
            if (message.Active)
            {
                if (message.Device is not { } device)
                {
                    // A call on the PC is not a phone call: not in this log (provisional).
                }
                else if (answered is { Talking: false } taken && taken.Record.PhoneId == device)
                {
                    // The phone that took Jarvis's call now talks with it (work item stage5/4).
                    answered = taken with { Talking = true };
                }
                else if (answered is not { Talking: true } && userCall is null)
                {
                    userCall = new CallRecord
                    {
                        At = now,
                        Direction = CallDirection.UserCalls,
                        Outcome = CallOutcome.Answered,
                        PhoneId = device,
                        Phone = NameOrId(device),
                        TalkFrom = now,
                    };
                }
            }
            else
            {
                if (answered is { Talking: true } over)
                {
                    jarvisEnded = (over.Id, over.Record);
                    answered = null;
                }

                userEnded = userCall;
                userCall = null;
            }
        }

        if (jarvisEnded is { } ended)
        {
            await ReplaceAsync(ended.Id, ended.Record with { Duration = Length(ended.Record, now) }, cancellationToken).ConfigureAwait(false);
        }

        if (userEnded is { } user)
        {
            await AddAsync(user with { Duration = Length(user, now) }, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The calls kept, most recent first.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The lines with their identity.</returns>
    public async Task<IReadOnlyList<StoredDocument<CallRecord>>> ReadAsync(CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var stored = await Calls().ReadPeriodAsync(now - KeptFor, now.AddMinutes(1), cancellationToken).ConfigureAwait(false);
        return [.. stored.OrderByDescending(line => line.Content.At).ThenByDescending(line => line.At)];
    }

    /// <summary>A page of the log for the phone's "Calls" screen (<see cref="PhoneLinkContract.GetCallLog"/>).</summary>
    /// <param name="page">The page, 0 for the most recent calls; a negative page is the first.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>At most <see cref="PhoneLinkContract.CallLogPageSize"/> calls, most recent first.</returns>
    public async Task<PhoneCallLogPage> PageAsync(int page, CancellationToken cancellationToken = default)
    {
        var all = await ReadAsync(cancellationToken).ConfigureAwait(false);
        var size = PhoneLinkContract.CallLogPageSize;
        var skip = (long)Math.Max(page, 0) * size;
        if (skip >= all.Count)
        {
            return PhoneCallLogPage.Empty;
        }

        var shown = all.Skip((int)skip).Take(size).Select(Entry).ToList();
        return new PhoneCallLogPage(shown, skip + size < all.Count);
    }

    /// <summary>Erases one line.</summary>
    /// <param name="id">Its identity.</param>
    /// <param name="cancellationToken">Cancels the erasing.</param>
    /// <returns>Whether it was there.</returns>
    public async Task<bool> DeleteAsync(DocumentId id, CancellationToken cancellationToken = default)
    {
        var deleted = await Calls().DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        lock (gate)
        {
            // A call still going on keeps no line to rewrite once it is erased.
            if (answered is { } taken && taken.Id == id)
            {
                answered = null;
            }
        }

        LogDeleted(deleted);
        Changed?.Invoke();
        return deleted;
    }

    /// <summary>Erases the whole log.</summary>
    /// <param name="cancellationToken">Cancels the erasing.</param>
    /// <returns>How many lines were erased.</returns>
    public async Task<int> ClearAsync(CancellationToken cancellationToken = default)
    {
        var count = await Calls().ClearAsync(cancellationToken).ConfigureAwait(false);
        lock (gate)
        {
            answered = null;
        }

        LogCleared(count);
        Changed?.Invoke();
        return count;
    }

    /// <summary>Erases the lines older than <see cref="KeptFor"/>. Called at start-up and every day; public for the tests.</summary>
    /// <param name="cancellationToken">Cancels the erasing.</param>
    /// <returns>How many lines were erased.</returns>
    public async Task<int> PurgeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var calls = Calls();
            var old = await calls.ReadPeriodAsync(DateTimeOffset.MinValue, time.GetUtcNow() - KeptFor, cancellationToken).ConfigureAwait(false);
            foreach (var line in old)
            {
                await calls.DeleteAsync(line.Id, cancellationToken).ConfigureAwait(false);
            }

            if (old.Count > 0)
            {
                LogPurged(old.Count, KeptFor.TotalDays);
                Changed?.Invoke();
            }

            return old.Count;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStoreFailed(exception);
            return 0;
        }
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // At start-up without holding it up, then every day.
        purger ??= time.CreateTimer(_ => _ = PurgeAsync(), null, PurgeEvery, PurgeEvery);
        _ = PurgeAsync(CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        purger?.Dispose();
        purger = null;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose() => purger?.Dispose();

    /// <summary>The line as the phone shows it.</summary>
    /// <param name="line">The stored line.</param>
    /// <returns>What travels to the phone.</returns>
    public static PhoneCallLogEntry Entry(StoredDocument<CallRecord> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var call = line.Content;
        return new PhoneCallLogEntry(line.Id.Value, call.At, call.Direction, call.Outcome, call.Phone, call.Duration, call.RequestText, call.Actions);
    }

    private static TimeSpan Length(CallRecord record, DateTimeOffset now) =>
        record.TalkFrom is { } from && now > from ? now - from : TimeSpan.Zero;

    // The line of a call that rang, or a new one when its ringing was not seen (unreachable, or the log came later).
    private CallRecord Rung(Guid ring, Guid request, int attempt)
    {
        lock (gate)
        {
            if (ringing.Remove(ring, out var record))
            {
                return record;
            }
        }

        return FromJarvis(ring, request, attempt);
    }

    private CallRecord FromJarvis(Guid ring, Guid request, int attempt)
    {
        var open = confirmations?.Current is { } current && current.Id == request ? current : null;
        return new CallRecord
        {
            At = time.GetUtcNow(),
            Direction = CallDirection.JarvisCalls,
            Ring = ring,
            Attempt = attempt,
            Request = request,
            RequestTitle = open?.Request.Requester.Name,
            RequestText = open?.Summary,
        };
    }

    private string NameOrId(string phone) => phones()?.NameOf(phone) ?? phone;

    private async Task<DocumentId?> AddAsync(CallRecord record, CancellationToken cancellationToken)
    {
        try
        {
            var stored = await Calls().AddAsync(record, record.At, cancellationToken).ConfigureAwait(false);
            LogWritten(record.Direction, record.Outcome, record.Phone ?? "-", record.Duration?.TotalSeconds);
            Changed?.Invoke();
            return stored.Id;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStoreFailed(exception);
            return null;
        }
    }

    // The store has no update: the line is erased and written again at the same time. Erased meanwhile: not written.
    private async Task ReplaceAsync(DocumentId id, CallRecord record, CancellationToken cancellationToken)
    {
        try
        {
            if (!await Calls().DeleteAsync(id, cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStoreFailed(exception);
            return;
        }

        await AddAsync(record, cancellationToken).ConfigureAwait(false);
    }

    private IDocumentCollection<CallRecord> Calls() => store.Collection<CallRecord>(Collection);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call log: {Direction} {Outcome} on {Phone}, {Seconds} s written")]
    private partial void LogWritten(CallDirection direction, CallOutcome outcome, string phone, double? seconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call log: one line erased by the user (found: {Found})")]
    private partial void LogDeleted(bool found);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call log: erased by the user ({Count} lines)")]
    private partial void LogCleared(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call log: {Count} lines older than {Days} days erased")]
    private partial void LogPurged(int count, double days);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Call log: the store could not be read or written")]
    private partial void LogStoreFailed(Exception exception);
}
