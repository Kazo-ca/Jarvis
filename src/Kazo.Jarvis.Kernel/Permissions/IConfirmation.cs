using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Kernel.Permissions;

/// <summary>
/// Asks the user to approve one action (ADR 0009, principle 2; ADR 0023). The decision point calls it for the
/// "Sensitive" and "Critical" classes; the slice <c>Permissions/Confirmation</c> answers. Only a human answer
/// approves: no model and no text coming from a model goes through here.
/// </summary>
public interface IConfirmation
{
    /// <summary>
    /// Opens a request and waits for its answer or an interruption, as long as it takes: Jarvis never decides in
    /// place of the user, so no timeout refuses for them (ADR 0023, section 4). Never throws for a refusal.
    /// </summary>
    /// <param name="request">What is asked, and by whom.</param>
    /// <param name="cancellationToken">An interruption of the turn: the request closes with <see cref="ConfirmationAnswer.Interrupted"/>.</param>
    /// <returns>The answer and its channel.</returns>
    ValueTask<ConfirmationOutcome> AskAsync(ConfirmationRequest request, CancellationToken cancellationToken = default);
}

/// <summary>One action to approve.</summary>
/// <param name="Requester">Who asks.</param>
/// <param name="Tool">The exact name of the tool.</param>
/// <param name="Summary">One sentence in the language of the assistant, written by the tool from its arguments, never by a model; <see langword="null"/> for the general sentence that names the tool.</param>
/// <param name="Detail">The exact arguments, nothing cut.</param>
/// <param name="Class">"Sensitive" or "Critical".</param>
/// <param name="Context">The turn the action was asked in.</param>
public sealed record ConfirmationRequest(
    ActionRequester Requester,
    string Tool,
    string? Summary,
    string Detail,
    ActionClass Class,
    ActionContext Context)
{
    /// <summary>The task that asks, when a task does (a Claude Code session): the fan shows the request in its panel.</summary>
    public string? TaskId { get; init; }
}

/// <summary>
/// The request that waits for the user, for whoever shows it besides the confirmation window: the task fan
/// (ADR 0010, section 2) and the badge of the orb (ADR 0011, section 4). A click here is a click on the PC, the
/// same channel as the buttons of the window.
/// </summary>
public interface IOpenConfirmations
{
    /// <summary>Raised after a request opened or closed, on any thread.</summary>
    event Action? Changed;

    /// <summary>The open request, or <see langword="null"/>. One at a time (ADR 0023).</summary>
    OpenConfirmation? Current { get; }

    /// <summary>A click on Approve or Refuse: accepted for both classes. Ignored when <paramref name="id"/> is no longer the open request.</summary>
    /// <param name="id">The request that was shown.</param>
    /// <param name="approved">Approve or refuse.</param>
    void Click(Guid id, bool approved);

    /// <summary>
    /// An answer from a paired phone (ADR 0030, section 4), from its notification or from the open app. The class
    /// "Critical" is approved only in the open app; a refusal is accepted from both. Ignored when
    /// <paramref name="id"/> is no longer the open request.
    /// </summary>
    /// <param name="id">The request that was shown.</param>
    /// <param name="approved">Approve or refuse.</param>
    /// <param name="phone">The paired phone, for the log.</param>
    /// <param name="inApp">Whether the answer comes from the open app rather than from the notification.</param>
    /// <returns>Whether the answer was taken.</returns>
    bool AnswerFromPhone(Guid id, bool approved, string phone, bool inApp);

    /// <summary>
    /// The end of the unlock prompt of the phone of a call (ADR 0032, section 6): unlocked approves through the strong
    /// channel <see cref="ConfirmationChannels.PhoneCall"/>, cancelled refuses, a failure is counted (three end the
    /// call, the request stays open), unavailable leaves the request waiting. Ignored when <paramref name="id"/> is
    /// no longer the open request.
    /// </summary>
    /// <param name="id">The request that was shown.</param>
    /// <param name="result">How the prompt ended.</param>
    /// <param name="phone">The paired phone, for the log.</param>
    /// <returns>Whether the answer was taken.</returns>
    bool AnswerFromCall(Guid id, PhoneUnlockResult result, string phone) => false;
}

/// <summary>The open request, as the confirmation window and the fan show it.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Request">What is asked, and by whom.</param>
/// <param name="Summary">The sentence shown and said.</param>
/// <param name="Listens">Whether a spoken answer is accepted.</param>
public sealed record OpenConfirmation(Guid Id, ConfirmationRequest Request, string Summary, bool Listens);

/// <summary>How a request ended.</summary>
public enum ConfirmationAnswer
{
    /// <summary>The user approved, through a channel the class accepts.</summary>
    Approved,

    /// <summary>The user refused, or answered something that is not an agreement.</summary>
    Refused,

    /// <summary>The turn was interrupted.</summary>
    Interrupted,
}

/// <summary>The answer to a request.</summary>
/// <param name="Answer">How it ended.</param>
/// <param name="Channel">The channel of the human answer (<see cref="ConfirmationChannels"/>), or <see langword="null"/> when there was none.</param>
public sealed record ConfirmationOutcome(ConfirmationAnswer Answer, string? Channel);

/// <summary>The channels of a human answer, as the log keeps them (ADR 0023, section 5).</summary>
public static class ConfirmationChannels
{
    /// <summary>A spoken answer, recognized by code.</summary>
    public const string Voice = "voice";

    /// <summary>A click in the confirmation window.</summary>
    public const string Click = "click";

    /// <summary>A paired phone, from its notification (ADR 0030, section 4): like the voice, enough for "Sensitive" only.</summary>
    public const string Phone = "phone";

    /// <summary>
    /// A paired phone, from its open app (ADR 0030, section 4): a strong channel like the click on the PC, so it also
    /// approves "Critical".
    /// </summary>
    public const string PhoneApp = "phone-app";

    /// <summary>
    /// The phone of a call, unlocked by its owner (ADR 0032, section 6): a strong channel, it approves "Sensitive" and
    /// "Critical". During a call the voice alone no longer approves either.
    /// </summary>
    public const string PhoneCall = "phone-call";
}

/// <summary>The turn an action was asked in: it decides what Jarvis says aloud (ADR 0023, section 2).</summary>
/// <param name="Turn">The turn, or <see cref="TurnId.None"/> outside a turn.</param>
/// <param name="Spoken">Whether the user spoke the request of this turn.</param>
public sealed record ActionContext(TurnId Turn, bool Spoken)
{
    /// <summary>An action asked outside a turn.</summary>
    public static ActionContext None { get; } = new(TurnId.None, false);
}
