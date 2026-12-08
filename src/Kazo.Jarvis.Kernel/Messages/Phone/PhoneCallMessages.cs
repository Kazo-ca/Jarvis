using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Kernel.Messages.Phone;

/// <summary>
/// A notice went to the phones (ADR 0030, section 3). Published by the notification desk once it is sent, so that the
/// calls (ADR 0032, section 1) count their delay from the notification without referencing that slice.
/// </summary>
/// <param name="Id">The notice: for an interaction request, the identifier of the request.</param>
/// <param name="Kind">What it is; only an interaction request can make the phone ring.</param>
public sealed record PhoneNoticeSent(Guid Id, PhoneNoticeKind Kind) : IEvent;

/// <summary>Jarvis rings the phones for an open request (ADR 0032, sections 2 and 3).</summary>
/// <param name="Ring">The identifier of this call.</param>
/// <param name="Request">The request that makes the phones ring.</param>
/// <param name="Phones">The phones that ring (<see cref="PhoneIdentity.Id"/>).</param>
/// <param name="Attempt">1 for the first call of the request, then each retry the settings allow.</param>
public sealed record CallRingStarted(Guid Ring, Guid Request, IReadOnlyList<string> Phones, int Attempt) : IEvent;

/// <summary>A phone took the call; the others stopped ringing (ADR 0032, section 3).</summary>
/// <param name="Ring">The call.</param>
/// <param name="Request">The request it rang for.</param>
/// <param name="Phone">The phone that accepted.</param>
public sealed record CallAnswered(Guid Ring, Guid Request, string Phone) : IEvent;

/// <summary>The user declined the call: no retry, the request stays open and notified (ADR 0032, section 2).</summary>
/// <param name="Ring">The call.</param>
/// <param name="Request">The request it rang for.</param>
/// <param name="Phone">The phone that declined.</param>
public sealed record CallDeclined(Guid Ring, Guid Request, string Phone) : IEvent;

/// <summary>A call that nobody took (ADR 0032, section 5).</summary>
/// <param name="Ring">The call.</param>
/// <param name="Request">The request it was for.</param>
/// <param name="Reason">Why.</param>
/// <param name="Attempt">Which call of the request it was.</param>
public sealed record CallMissed(Guid Ring, Guid Request, CallMissReason Reason, int Attempt) : IEvent;

/// <summary>Why a call was not taken.</summary>
public enum CallMissReason
{
    /// <summary>The phones rang for <see cref="PhoneLinkContract.RingTime"/> and nobody accepted.</summary>
    NoAnswer,

    /// <summary>No paired phone reached the PC: nothing rang.</summary>
    Unreachable,

    /// <summary>The request was answered or closed elsewhere (PC, notification) while the phones rang.</summary>
    RequestClosed,
}
