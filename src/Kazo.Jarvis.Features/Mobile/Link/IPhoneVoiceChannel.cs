using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Features.Mobile.Link;

/// <summary>
/// What <see cref="PhoneVoiceDesk"/> sends to one phone (ADR 0029, section 8). The hub of <c>Kazo.Jarvis.Mobile.Server</c>
/// carries it, because this library cannot depend on ASP.NET Core (the phone loads it for its display components).
/// </summary>
public interface IPhoneVoiceChannel
{
    /// <summary>A turn listens to <paramref name="phone"/>: it opens its microphone and streams.</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <param name="turn">The turn number.</param>
    /// <returns>When it is sent.</returns>
    Task ListenNowAsync(string phone, long turn);

    /// <summary>The listening of <paramref name="turn"/> is over: <paramref name="phone"/> closes its microphone.</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <param name="turn">The turn number.</param>
    /// <returns>When it is sent.</returns>
    Task StopListeningAsync(string phone, long turn);

    /// <summary>Plays a sentence on <paramref name="phone"/>.</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <param name="clip">The sentence.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Whether it was played; <see langword="false"/> when the phone is gone.</returns>
    Task<bool> PlayAsync(string phone, PhoneVoiceClip clip, CancellationToken cancellationToken);

    /// <summary>Stops the voice of <paramref name="phone"/> at once (US1.12).</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <returns>When it is sent.</returns>
    Task StopVoiceAsync(string phone);
}
