namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>Where the sound of a call goes, as in Android's Phone app (ADR 0029, section 4).</summary>
public enum PhoneAudioOutput
{
    /// <summary>The earpiece, held to the ear ("combiné").</summary>
    Earpiece,

    /// <summary>The loudspeaker.</summary>
    Speaker,

    /// <summary>A Bluetooth headset or car.</summary>
    Bluetooth,
}

/// <summary>The audio mode of a call (ADR 0029, section 4), chosen in the "Audio source" settings.</summary>
public enum PhoneCallAudioMode
{
    /// <summary>Telecommunication: like a phone call, so the car and communication devices take it. The default.</summary>
    Communication,

    /// <summary>Media: like music or a video.</summary>
    Media,
}

/// <summary>
/// The audio of a call on the phone (ADR 0029, sections 4 and 9): the telecommunication mode and the choice of the
/// output. Implemented by the Android host (the call declared to Android through a self-managed
/// <c>ConnectionService</c>, so the car and Android Auto see it, otherwise <c>AudioManager</c>); unavailable in a
/// browser, simulated by the Web host.
/// </summary>
public interface IPhoneCallAudio
{
    /// <summary>
    /// The call was ended outside the app: the hang-up button of the car, of a headset, or Android itself (another call).
    /// The screen hangs up with the PC too.
    /// </summary>
    event Action? EndedOutside;

    /// <summary>The outputs usable or the current one changed by themselves (a Bluetooth device came or went).</summary>
    event Action? OutputsChanged;

    /// <summary>Whether the output can be chosen here.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The availability.</returns>
    Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>The outputs usable now; Bluetooth only when a device is connected.</summary>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The outputs.</returns>
    Task<IReadOnlyList<PhoneAudioOutput>> ListOutputsAsync(CancellationToken cancellationToken = default);

    /// <summary>The output of the call going on, or <see langword="null"/> outside a call.</summary>
    PhoneAudioOutput? Current { get; }

    /// <summary>The audio mode of the call going on, or <see langword="null"/> outside a call.</summary>
    PhoneCallAudioMode? Mode { get; }

    /// <summary>The call starts: the phone switches to <paramref name="mode"/> on <paramref name="output"/>, or the closest output usable.</summary>
    /// <param name="mode">The audio mode.</param>
    /// <param name="output">The output wanted.</param>
    /// <param name="cancellationToken">Cancels the switch.</param>
    /// <returns>When it is done.</returns>
    Task EnterCallAsync(PhoneCallAudioMode mode, PhoneAudioOutput output, CancellationToken cancellationToken = default);

    /// <summary>Moves the call to another output.</summary>
    /// <param name="output">The output.</param>
    /// <param name="cancellationToken">Cancels the switch.</param>
    /// <returns>Whether it is now on that output.</returns>
    Task<bool> SelectOutputAsync(PhoneAudioOutput output, CancellationToken cancellationToken = default);

    /// <summary>The call ends: the phone goes back to its normal audio.</summary>
    /// <returns>When it is done.</returns>
    Task LeaveCallAsync();
}
