using Kazo.Jarvis.Kernel.Assistant;

namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// What the phone and the PC say to each other (ADR 0028, sections 2 and 3): the path of the hub, the names of its
/// methods and the shapes that travel. Shared by the hub of the PC and the link of the phone, which have no other
/// type in common. Plain data only, so that it goes through JSON both ways.
/// </summary>
public static class PhoneLinkContract
{
    /// <summary>The path of the hub on the PC server.</summary>
    public const string HubPath = "/phone-link";

    /// <summary>The query parameter that carries the device token (SignalR puts the access token there for WebSocket).</summary>
    public const string TokenParameter = "access_token";

    /// <summary>Phone to PC: send a typed text. Argument: the text. Returns whether the PC took it.</summary>
    public const string SubmitText = "SubmitText";

    /// <summary>Phone to PC: ask the current state and the recent exchanges. Returns a <see cref="PhoneSnapshot"/>.</summary>
    public const string GetSnapshot = "GetSnapshot";

    /// <summary>PC to phone: the orb changed. Argument: a <see cref="PhoneOrbState"/>.</summary>
    public const string OrbChanged = "OrbChanged";

    /// <summary>PC to phone: a turn was answered. Argument: a <see cref="PhoneExchange"/>.</summary>
    public const string Answered = "Answered";
}

/// <summary>What the orb of the phone shows: the inputs of the orb component, nothing more.</summary>
/// <param name="Look">The look of the assistant.</param>
/// <param name="DelegatedTasks">The number of background tasks.</param>
/// <param name="PendingDecisions">The number of decisions waiting for the user.</param>
/// <param name="Fault">The cause of the fault, or <see langword="null"/>.</param>
public sealed record PhoneOrbState(AssistantLook Look, int DelegatedTasks, int PendingDecisions, FaultCause? Fault)
{
    /// <summary>The state shown before the PC answers.</summary>
    public static PhoneOrbState Initial { get; } = new(AssistantLook.Idle, 0, 0, null);

    /// <summary>The orb state of an assistant state.</summary>
    /// <param name="state">The state of the PC.</param>
    /// <returns>What the phone shows.</returns>
    public static PhoneOrbState Of(AssistantState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new(state.Look, state.DelegatedTasks, state.Interaction is null ? 0 : 1, state.Fault?.Cause);
    }
}

/// <summary>An answered exchange, as the phone shows it.</summary>
/// <param name="Key">The identity of the stored turn.</param>
/// <param name="At">When the request was made.</param>
/// <param name="Request">The request.</param>
/// <param name="Answer">The answer.</param>
public sealed record PhoneExchange(Guid Key, DateTimeOffset At, string Request, string Answer);

/// <summary>What the phone gets when it connects.</summary>
/// <param name="Orb">The orb now.</param>
/// <param name="Exchanges">The recent exchanges, oldest first.</param>
public sealed record PhoneSnapshot(PhoneOrbState Orb, IReadOnlyList<PhoneExchange> Exchanges);
