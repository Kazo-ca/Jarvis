using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// The only way from the phone to the PC (ADR 0028, section 2). The phone slices read and send through it, whatever
/// carries it. It grows with the work items: the voice, the pending requests and the notifications come next.
/// </summary>
public interface IPcLink
{
    /// <summary>Raised when anything this link shows changes. May come from any thread.</summary>
    event Action? Changed;

    /// <summary>Whether the PC is reached (US4.12).</summary>
    PcLinkStatus Status { get; }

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

    /// <summary>Starts reaching the PC, and keeps trying until it is reached. Calling it again does nothing.</summary>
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
}

/// <summary>The state of the link to the PC.</summary>
public enum PcLinkStatus
{
    /// <summary>Not started.</summary>
    Stopped,

    /// <summary>First attempt in progress.</summary>
    Connecting,

    /// <summary>The PC answers.</summary>
    Connected,

    /// <summary>The link was lost; a new attempt is on its way.</summary>
    Reconnecting,

    /// <summary>The PC does not answer, or refused the phone; a new attempt comes later (US4.12).</summary>
    Unreachable,
}

/// <summary>Where the PC is and how the phone proves who it is.</summary>
/// <param name="Address">The address of the PC server, without the path of the hub.</param>
/// <param name="Token">The token of this phone (US4.2).</param>
public sealed record PcLinkOptions(Uri Address, string Token);
