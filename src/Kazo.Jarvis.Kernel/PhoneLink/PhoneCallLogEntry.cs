namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>Who called (ADR 0032, section 7).</summary>
public enum CallDirection
{
    /// <summary>Jarvis rang the phones for an open request.</summary>
    JarvisCalls,

    /// <summary>The user started the call from a phone.</summary>
    UserCalls,
}

/// <summary>How a call ended (ADR 0032, section 7).</summary>
public enum CallOutcome
{
    /// <summary>Someone took the call: a phone accepted Jarvis's call, or the user called.</summary>
    Answered,

    /// <summary>The phones rang and nobody accepted, or the request was closed elsewhere while they rang.</summary>
    Missed,

    /// <summary>The user declined Jarvis's call.</summary>
    Declined,

    /// <summary>No paired phone reached the PC: nothing rang.</summary>
    Unreachable,
}

/// <summary>An action asked during a call, and whether it was allowed (ADR 0032, sections 6 and 7).</summary>
/// <param name="Text">What was asked, as the permission request says it. Shown, never obeyed.</param>
/// <param name="Allowed">Whether it was allowed.</param>
public sealed record CallAction(string Text, bool Allowed);

/// <summary>A line of the call log, as the PC page and the phone's "Calls" screen show it (ADR 0032, section 7).</summary>
/// <param name="Id">The identity of the line, to erase it.</param>
/// <param name="At">When the call started (rang, or was started by the user).</param>
/// <param name="Direction">Who called.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Phone">
/// The name of the phone that answered, declined or called, as it was paired; <see langword="null"/> when no phone did.
/// </param>
/// <param name="Duration">How long the user and Jarvis talked; <see langword="null"/> when they did not, or the call goes on.</param>
/// <param name="Request">The summary of the request that made the phones ring; <see langword="null"/> for a call from the user.</param>
/// <param name="Actions">The actions asked during the call, with their answer.</param>
public sealed record PhoneCallLogEntry(
    Guid Id,
    DateTimeOffset At,
    CallDirection Direction,
    CallOutcome Outcome,
    string? Phone,
    TimeSpan? Duration,
    string? Request,
    IReadOnlyList<CallAction> Actions);

/// <summary>A page of the call log for the phone (<see cref="PhoneLinkContract.GetCallLog"/>).</summary>
/// <param name="Calls">The calls, most recent first.</param>
/// <param name="More">Whether older calls follow on the next page.</param>
public sealed record PhoneCallLogPage(IReadOnlyList<PhoneCallLogEntry> Calls, bool More)
{
    /// <summary>No call.</summary>
    public static PhoneCallLogPage Empty { get; } = new([], false);
}
