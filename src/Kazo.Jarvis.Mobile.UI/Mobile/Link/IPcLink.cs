using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// The only way from the phone to the PC (ADR 0028, section 2). The phone slices read and send through it, whatever
/// carries it. It carries the text, the voice (ADR 0029) and the notifications (ADR 0030).
/// </summary>
public interface IPcLink
{
    /// <summary>Raised when anything this link shows changes. May come from any thread.</summary>
    event Action? Changed;

    /// <summary>Whether the PC is reached (US4.12).</summary>
    PcLinkStatus Status { get; }

    /// <summary>The address of the PC the link uses or tries now (US4.11), or <see langword="null"/>.</summary>
    Uri? Address { get; }

    /// <summary>What the orb shows, as the PC last said.</summary>
    PhoneOrbState Orb { get; }

    /// <summary>The answered exchanges known, oldest first.</summary>
    IReadOnlyList<PhoneExchange> Exchanges { get; }

    /// <summary>The call, as this phone sees it (ADR 0029, section 4).</summary>
    PhoneCallState Call { get; }

    /// <summary>Whether the microphone of this phone streams to the PC now (a turn of the call listens to it).</summary>
    bool Listening { get; }

    /// <summary>Whether a sentence of Jarvis plays on this phone now.</summary>
    bool Speaking { get; }

    /// <summary>How many sentences of Jarvis this phone played since it started.</summary>
    int SentencesPlayed { get; }

    /// <summary>Why the microphone could not open for the last turn of the call, or <see langword="null"/>.</summary>
    NativeAvailability? MicrophoneProblem { get; }

    /// <summary>The approval request waiting on the PC (ADR 0030, section 5), or <see langword="null"/>.</summary>
    PhoneNotice? OpenRequest { get; }

    /// <summary>The call from Jarvis ringing on this phone (ADR 0032, section 2), or <see langword="null"/>.</summary>
    PhoneRing? IncomingCall { get; }

    /// <summary>
    /// Starts reaching the paired PC, and keeps trying until it is reached. Calling it again does nothing. A PC paired
    /// or forgotten later is followed without a new call.
    /// </summary>
    /// <param name="cancellationToken">Cancels the first attempt only.</param>
    /// <returns>When the first attempt is done, reached or not.</returns>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends a typed text to the PC.</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC took it; <see langword="false"/> when it is not reached.</returns>
    Task<bool> SubmitTextAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>Sends a recording made with "Send" (ADR 0029, section 1).</summary>
    /// <param name="wav">The WAV file (<see cref="PhoneWav"/>).</param>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC took it; the phone keeps it otherwise.</returns>
    Task<bool> SubmitRecordingAsync(byte[] wav, CancellationToken cancellationToken = default);

    /// <summary>Stops Jarvis without listening again (ADR 0029, section 1).</summary>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC got it.</returns>
    Task<bool> StopJarvisAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts the call on this phone (ADR 0029, section 4).</summary>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC got it.</returns>
    Task<bool> StartCallAsync(CancellationToken cancellationToken = default);

    /// <summary>Hangs up (ADR 0029, section 4).</summary>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC got it.</returns>
    Task<bool> EndCallAsync(CancellationToken cancellationToken = default);

    /// <summary>The orb was tapped during the call (ADR 0029, section 2).</summary>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC got it.</returns>
    Task<bool> ActivateAsync(CancellationToken cancellationToken = default);

    /// <summary>"Approve" or "Refuse" for the open request (ADR 0030, section 4).</summary>
    /// <param name="id">The request shown.</param>
    /// <param name="approved">Approve or refuse.</param>
    /// <param name="inApp">Whether it comes from the open app (a strong channel) rather than from a notification.</param>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC took it; <see langword="false"/> when the request is closed or the PC not reached.</returns>
    Task<bool> AnswerConfirmationAsync(Guid id, bool approved, bool inApp, CancellationToken cancellationToken = default);

    /// <summary>
    /// "Accept" or "Decline" for the call ringing (ADR 0032, section 2). Accepted and taken by the PC, the call mode of
    /// ADR 0029 starts on this phone.
    /// </summary>
    /// <param name="ring">The call shown.</param>
    /// <param name="accept">Accept or decline.</param>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC took it; <see langword="false"/> when another phone took the call, it is over, or the PC is not reached.</returns>
    Task<bool> AnswerIncomingCallAsync(Guid ring, bool accept, CancellationToken cancellationToken = default);

    /// <summary>Reads a page of the call log of the PC, for the "Calls" screen (ADR 0032, section 7).</summary>
    /// <param name="page">The page, 0 for the most recent calls.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The page, or <see langword="null"/> when the PC is not reached or did not answer.</returns>
    Task<PhoneCallLogPage?> GetCallLogAsync(int page, CancellationToken cancellationToken = default);
}

/// <summary>The state of the link to the PC.</summary>
public enum PcLinkStatus
{
    /// <summary>Not started.</summary>
    Stopped,

    /// <summary>The phone is paired with no PC: the pairing screen shows (US4.2).</summary>
    NotPaired,

    /// <summary>First attempt in progress.</summary>
    Connecting,

    /// <summary>The PC answers.</summary>
    Connected,

    /// <summary>The link was lost; a new attempt is on its way.</summary>
    Reconnecting,

    /// <summary>The PC does not answer, or refused the phone; a new attempt comes later (US4.12).</summary>
    Unreachable,
}
