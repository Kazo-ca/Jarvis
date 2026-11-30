using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Conversation;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messaging;

namespace Kazo.Jarvis.Features.Projects.View;

/// <summary>A message written in a thread while Jarvis was busy, kept until it can be sent.</summary>
/// <param name="Id">Its number, to take it back.</param>
/// <param name="Address">The thread it was written in.</param>
/// <param name="Text">The message, without its <c>T3&gt;</c> prefix.</param>
/// <param name="At">When it was written.</param>
public sealed record KeptMessage(long Id, ThreadAddress Address, string Text, DateTimeOffset At);

/// <summary>What became of a message written in a thread.</summary>
public enum KeptOutcome
{
    /// <summary>Jarvis was at rest: the message is sent.</summary>
    Sent,

    /// <summary>Jarvis is busy: the message is kept and sent when it is at rest.</summary>
    Kept,

    /// <summary>Too many messages wait already: this one is not taken.</summary>
    Full,
}

/// <summary>
/// The messages written in the thread of a subject while Jarvis listens, thinks or speaks (Benoit, 2026-11-30:
/// kept, and sent when Jarvis is done). The state machine takes a typed text only at rest, so the messages wait
/// here, in the order they were written, and one is sent each time Jarvis comes back to rest. A message leaves
/// the list only when its turn started: an announcement that takes the rest first does not lose it. Kept in
/// memory: a message that still waits when Jarvis closes is lost.
/// </summary>
public sealed class KeptMessages : IEventHandler<AssistantStateChanged>, IEventHandler<TurnStarted>
{
    /// <summary>The most messages that wait at once.</summary>
    public const int Most = 20;

    private readonly IMessageBus bus;
    private readonly IAssistantStateReader state;
    private readonly TimeProvider time;
    private readonly Lock gate = new();
    private readonly List<KeptMessage> waiting = [];
    private long last;

    /// <summary>Creates the list.</summary>
    /// <param name="bus">Where a message is sent.</param>
    /// <param name="state">Whether Jarvis is at rest.</param>
    /// <param name="time">The clock.</param>
    public KeptMessages(IMessageBus bus, IAssistantStateReader state, TimeProvider time)
    {
        this.bus = bus;
        this.state = state;
        this.time = time;
    }

    /// <summary>Raised when a message is kept, sent or taken back; on any thread.</summary>
    public event Action? Changed;

    /// <summary>The messages that wait, oldest first.</summary>
    public IReadOnlyList<KeptMessage> Waiting
    {
        get
        {
            lock (gate)
            {
                return [.. waiting];
            }
        }
    }

    /// <summary>Sends a message now when Jarvis is at rest and nothing waits before it; keeps it otherwise.</summary>
    /// <param name="address">The thread it is written in.</param>
    /// <param name="text">The message.</param>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>What became of it.</returns>
    public async ValueTask<KeptOutcome> SendAsync(ThreadAddress address, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var atRest = state.Current.Phase == AssistantPhase.Idle;
        lock (gate)
        {
            if (waiting.Count >= Most)
            {
                return KeptOutcome.Full;
            }

            // Even at rest the message goes through the list: it leaves it when its turn starts, so a text the
            // state machine ignored (Jarvis began something in between) is sent again.
            waiting.Add(new KeptMessage(++last, address, text, time.GetUtcNow()));
            atRest &= waiting.Count == 1;
        }

        Changed?.Invoke();
        if (!atRest)
        {
            return KeptOutcome.Kept;
        }

        await SendFirstAsync(cancellationToken).ConfigureAwait(false);
        return KeptOutcome.Sent;
    }

    /// <summary>Takes back a message that still waits.</summary>
    /// <param name="id">Its number.</param>
    /// <returns><see langword="false"/> when it was sent already.</returns>
    public bool Remove(long id)
    {
        bool removed;
        lock (gate)
        {
            removed = waiting.RemoveAll(message => message.Id == id) > 0;
        }

        if (removed)
        {
            Changed?.Invoke();
        }

        return removed;
    }

    /// <inheritdoc />
    public ValueTask HandleAsync(AssistantStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Current.Phase == AssistantPhase.Idle ? SendFirstAsync(cancellationToken) : ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask HandleAsync(TurnStarted message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        bool removed;
        lock (gate)
        {
            // The turn of the first message started: it no longer waits.
            removed = message.Input == TurnInput.Text && waiting is [var first, ..] && first.Address == message.Thread && first.Text == message.Text;
            if (removed)
            {
                waiting.RemoveAt(0);
            }
        }

        if (removed)
        {
            Changed?.Invoke();
        }

        return ValueTask.CompletedTask;
    }

    private async ValueTask SendFirstAsync(CancellationToken cancellationToken)
    {
        KeptMessage? first;
        lock (gate)
        {
            first = waiting.FirstOrDefault();
        }

        if (first is not null)
        {
            await bus.PublishAsync<AssistantInput>(new TextSubmitted(first.Text) { Thread = first.Address }, cancellationToken).ConfigureAwait(false);
        }
    }
}
