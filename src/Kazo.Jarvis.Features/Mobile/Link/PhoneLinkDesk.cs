using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Features.Mobile.Link;

/// <summary>
/// The PC side of the phone link (ADR 0028, section 3), without any network: it turns the kernel messages into what
/// the phone shows and the phone's requests into kernel messages, with no logic of its own. The SignalR hub of
/// <c>Kazo.Jarvis.Mobile.Server</c> only carries what this desk gives and takes, because a library that depends on
/// ASP.NET Core cannot be loaded by the phone, which references <c>Features</c> for its display components.
/// </summary>
public sealed class PhoneLinkDesk : IEventHandler<AssistantStateChanged>, IEventHandler<TurnAnswered>, IEventHandler<CallStateChanged>
{
    /// <summary>How many answered exchanges are kept for a phone that connects.</summary>
    public const int KeptExchanges = 20;

    private readonly IMessageBus bus;
    private readonly IAssistantStateReader state;
    private readonly Lock gate = new();
    private readonly Queue<PhoneExchange> exchanges = new();
    private PhoneOrbState? orb;
    private CallStateChanged call = new(false, null);

    /// <summary>Creates the desk.</summary>
    /// <param name="bus">Where the phone's requests go.</param>
    /// <param name="state">The assistant state when no change has come yet.</param>
    public PhoneLinkDesk(IMessageBus bus, IAssistantStateReader state)
    {
        this.bus = bus;
        this.state = state;
    }

    /// <summary>Raised when the orb of the phone must change.</summary>
    public event Func<PhoneOrbState, Task>? OrbChanged;

    /// <summary>Raised when a turn is answered.</summary>
    public event Func<PhoneExchange, Task>? Answered;

    /// <summary>Raised when the call starts or ends (ADR 0029, section 4; US5.7). Each phone is told how it sees it (<see cref="CallFor"/>).</summary>
    public event Func<Task>? CallChanged;

    /// <summary>The call as <paramref name="phone"/> sees it.</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <returns>Whether a call goes on, and whether on this phone.</returns>
    public PhoneCallState CallFor(string? phone)
    {
        lock (gate)
        {
            return new(call.Active, call.Active && phone is not null && string.Equals(call.Device, phone, StringComparison.Ordinal));
        }
    }

    /// <summary>The orb now, the recent exchanges and the call, for a phone that connects.</summary>
    /// <param name="phone">The name of the phone, to tell whether the call is on it.</param>
    /// <returns>The snapshot.</returns>
    public PhoneSnapshot Snapshot(string? phone = null)
    {
        var callState = CallFor(phone);
        lock (gate)
        {
            return new(orb ?? PhoneOrbState.Of(state.Current), exchanges.ToArray()) { Call = callState };
        }
    }

    /// <summary>
    /// A text typed on the phone: a new turn, as if typed in the conversation window. The state machine refuses it
    /// when Jarvis is busy, as it does for the window.
    /// </summary>
    /// <param name="text">The text typed.</param>
    /// <param name="cancellationToken">Cancels the publication.</param>
    /// <returns>Whether the text was sent; an empty one is not.</returns>
    public async ValueTask<bool> SubmitTextAsync(string? text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        await bus.PublishAsync<AssistantInput>(new TextSubmitted(text.Trim()), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(AssistantStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var next = PhoneOrbState.Of(message.Current);
        lock (gate)
        {
            if (next == orb)
            {
                return;
            }

            orb = next;
        }

        if (OrbChanged is { } changed)
        {
            await changed(next).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(TurnAnswered message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var exchange = new PhoneExchange(message.Key, message.At, message.Request, message.Answer);
        lock (gate)
        {
            exchanges.Enqueue(exchange);
            while (exchanges.Count > KeptExchanges)
            {
                exchanges.Dequeue();
            }
        }

        if (Answered is { } answered)
        {
            await answered(exchange).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (gate)
        {
            call = message;
        }

        if (CallChanged is { } changed)
        {
            await changed().ConfigureAwait(false);
        }
    }
}
