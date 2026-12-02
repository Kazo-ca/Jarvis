using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// Where the phone plays the voice of Jarvis (ADR 0029, section 9): one sentence of 16-bit PCM at a time. Implemented
/// by the Android host (<c>AudioTrack</c>), by the browser (Web Audio) and simulated by the Web host.
/// </summary>
public interface IPhoneSpeaker
{
    /// <summary>Whether the voice can be played.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The availability.</returns>
    Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>Plays one sentence.</summary>
    /// <param name="clip">The sentence.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>When it has been played or stopped: whether it was played to the end.</returns>
    Task<bool> PlayAsync(PhoneVoiceClip clip, CancellationToken cancellationToken = default);

    /// <summary>Stops the sentence playing at once (US1.12).</summary>
    void Stop();
}
