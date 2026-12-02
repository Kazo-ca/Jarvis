namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>The "Audio source" section of the phone settings (ADR 0029, section 4).</summary>
/// <param name="CallMode">The audio mode of a call; telecommunication by default.</param>
/// <param name="CallOutput">The output a call starts on; the earpiece by default.</param>
public sealed record PhoneAudioSettings(PhoneCallAudioMode CallMode = PhoneCallAudioMode.Communication, PhoneAudioOutput CallOutput = PhoneAudioOutput.Earpiece)
{
    /// <summary>The settings of a new phone.</summary>
    public static PhoneAudioSettings Default { get; } = new();
}

/// <summary>
/// The settings kept on the phone (ADR 0029, section 4): the Android preferences in the MAUI host, memory elsewhere.
/// The rest of the settings stays on the PC.
/// </summary>
public interface IPhoneSettings
{
    /// <summary>Reads the "Audio source" section.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The section, or its defaults.</returns>
    Task<PhoneAudioSettings> ReadAudioAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves the "Audio source" section.</summary>
    /// <param name="settings">The section.</param>
    /// <param name="cancellationToken">Cancels the saving.</param>
    /// <returns>When it is saved.</returns>
    Task SaveAudioAsync(PhoneAudioSettings settings, CancellationToken cancellationToken = default);
}

/// <summary>Settings kept in memory: the browser and the Web host, where nothing lasts after the page.</summary>
public sealed class MemoryPhoneSettings : IPhoneSettings
{
    private PhoneAudioSettings audio = PhoneAudioSettings.Default;

    /// <inheritdoc />
    public Task<PhoneAudioSettings> ReadAudioAsync(CancellationToken cancellationToken = default) => Task.FromResult(Volatile.Read(ref audio));

    /// <inheritdoc />
    public Task SaveAudioAsync(PhoneAudioSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Volatile.Write(ref audio, settings);
        return Task.CompletedTask;
    }
}
