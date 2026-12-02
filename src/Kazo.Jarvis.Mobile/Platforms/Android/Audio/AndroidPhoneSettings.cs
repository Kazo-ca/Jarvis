using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Maui.Storage;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>The settings of the phone in the Android preferences (ADR 0029, section 4).</summary>
public sealed class AndroidPhoneSettings : IPhoneSettings
{
    private const string CallModeKey = "audio.call-mode";
    private const string CallOutputKey = "audio.call-output";

    /// <inheritdoc />
    public Task<PhoneAudioSettings> ReadAudioAsync(CancellationToken cancellationToken = default)
    {
        var mode = Enum.TryParse<PhoneCallAudioMode>(Preferences.Default.Get(CallModeKey, string.Empty), out var savedMode) ? savedMode : PhoneAudioSettings.Default.CallMode;
        var output = Enum.TryParse<PhoneAudioOutput>(Preferences.Default.Get(CallOutputKey, string.Empty), out var savedOutput) ? savedOutput : PhoneAudioSettings.Default.CallOutput;
        return Task.FromResult(new PhoneAudioSettings(mode, output));
    }

    /// <inheritdoc />
    public Task SaveAudioAsync(PhoneAudioSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Preferences.Default.Set(CallModeKey, settings.CallMode.ToString());
        Preferences.Default.Set(CallOutputKey, settings.CallOutput.ToString());
        return Task.CompletedTask;
    }
}
