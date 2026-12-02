namespace Kazo.Jarvis.Kernel.Audio;

/// <summary>
/// The microphone and the output of a paired device, by its name (ADR 0029, section 2). A turn started by a phone
/// (<c>TurnStarted.Device</c>) is listened to and spoken through it, so the voice slices need no knowledge of the
/// phone: the transcription reads <see cref="MicrophoneOf"/>, the speech plays on <see cref="PlaybackOf"/>. The phone
/// link slice implements it; a host without phones registers none.
/// </summary>
public interface IDeviceAudio
{
    /// <summary>What the device's microphone sends, 16 kHz mono (<see cref="MicrophoneFormat"/>).</summary>
    /// <param name="device">The name of the paired device.</param>
    /// <returns>The source, or <see langword="null"/> when the device is not reached.</returns>
    IMicrophoneSource? MicrophoneOf(string device);

    /// <summary>The device's output, where the voice of its turns plays (US4.10).</summary>
    /// <param name="device">The name of the paired device.</param>
    /// <returns>The output, or <see langword="null"/> when the device is not reached.</returns>
    IAudioPlayback? PlaybackOf(string device);
}
