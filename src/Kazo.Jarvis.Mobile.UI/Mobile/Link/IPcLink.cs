using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// The only way from the phone to the PC (ADR 0028, section 2). The phone slices read and send through it, whatever
/// carries it. It grows with the work items: the voice, the pending requests and the notifications come next.
/// </summary>
public interface IPcLink
{
    /// <summary>Raised when <see cref="Status"/>, <see cref="Orb"/> or <see cref="Exchanges"/> change. May come from any thread.</summary>
    event Action? Changed;

    /// <summary>Whether the PC is reached (US4.12).</summary>
    PcLinkStatus Status { get; }

    /// <summary>What the orb shows, as the PC last said.</summary>
    PhoneOrbState Orb { get; }

    /// <summary>The answered exchanges known, oldest first.</summary>
    IReadOnlyList<PhoneExchange> Exchanges { get; }

    /// <summary>Starts reaching the PC, and keeps trying until it is reached. Calling it again does nothing.</summary>
    /// <param name="cancellationToken">Cancels the first attempt only.</param>
    /// <returns>When the first attempt is done, reached or not.</returns>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends a typed text to the PC.</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Cancels the sending.</param>
    /// <returns>Whether the PC took it; <see langword="false"/> when it is not reached.</returns>
    Task<bool> SubmitTextAsync(string text, CancellationToken cancellationToken = default);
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
