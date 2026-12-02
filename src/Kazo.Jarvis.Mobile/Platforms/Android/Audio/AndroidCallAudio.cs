using Android.Content;
using Android.Media;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Maui.ApplicationModel;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The audio of a call on Android (ADR 0029, section 4): in telecommunication mode (<c>MODE_IN_COMMUNICATION</c>) the
/// sound goes through the earpiece, the speaker or Bluetooth like a phone call, which the car and the other
/// communication devices take. From Android 12 the output is a communication device; before it, the speakerphone
/// and Bluetooth SCO switches. The microphone and the speaker read <see cref="InCommunication"/> to open in the same mode.
/// </summary>
public sealed class AndroidCallAudio : IPhoneCallAudio
{
    /// <inheritdoc />
    public PhoneAudioOutput? Current { get; private set; }

    /// <inheritdoc />
    public PhoneCallAudioMode? Mode { get; private set; }

    /// <summary>Whether a call goes on in telecommunication mode.</summary>
    public bool InCommunication => Mode == PhoneCallAudioMode.Communication;

    private static AudioManager Manager =>
        (AudioManager)(Platform.AppContext.GetSystemService(Context.AudioService) ?? throw new InvalidOperationException("No audio service."));

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Mode == PhoneCallAudioMode.Media ? NativeAvailability.Unavailable(NativeReasons.NotSupported) : NativeAvailability.Available);

    /// <inheritdoc />
    public Task<IReadOnlyList<PhoneAudioOutput>> ListOutputsAsync(CancellationToken cancellationToken = default)
    {
        // In media mode Android routes the sound by itself (Bluetooth when connected, otherwise the speaker).
        if (Mode == PhoneCallAudioMode.Media)
        {
            return Task.FromResult<IReadOnlyList<PhoneAudioOutput>>([]);
        }

        List<PhoneAudioOutput> outputs = [PhoneAudioOutput.Earpiece, PhoneAudioOutput.Speaker];
        if (BluetoothConnected())
        {
            outputs.Add(PhoneAudioOutput.Bluetooth);
        }

        return Task.FromResult<IReadOnlyList<PhoneAudioOutput>>(outputs);
    }

    /// <inheritdoc />
    public async Task EnterCallAsync(PhoneCallAudioMode mode, PhoneAudioOutput output, CancellationToken cancellationToken = default)
    {
        Mode = mode;
        if (mode == PhoneCallAudioMode.Media)
        {
            Current = null;
            return;
        }

        await MainThread.InvokeOnMainThreadAsync(() => Manager.Mode = global::Android.Media.Mode.InCommunication).ConfigureAwait(false);

        // The output wanted, or the earpiece when it is not there (Bluetooth switched off since).
        if (!await SelectOutputAsync(output, cancellationToken).ConfigureAwait(false))
        {
            await SelectOutputAsync(PhoneAudioOutput.Earpiece, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task<bool> SelectOutputAsync(PhoneAudioOutput output, CancellationToken cancellationToken = default)
    {
        if (Mode != PhoneCallAudioMode.Communication)
        {
            return Task.FromResult(false);
        }

        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            var manager = Manager;
            bool selected;
            if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                var device = manager.AvailableCommunicationDevices.FirstOrDefault(candidate => OutputOf(candidate.Type) == output);
                selected = device is not null && manager.SetCommunicationDevice(device);
            }
            else
            {
                selected = SelectBefore12(manager, output);
            }

            if (selected)
            {
                Current = output;
            }

            return selected;
        });
    }

    /// <inheritdoc />
    public async Task LeaveCallAsync()
    {
        var wasCommunication = InCommunication;
        (Mode, Current) = (null, null);
        if (!wasCommunication)
        {
            return;
        }

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            var manager = Manager;
            if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                manager.ClearCommunicationDevice();
            }
            else
            {
                SelectBefore12(manager, PhoneAudioOutput.Earpiece);
            }

            manager.Mode = global::Android.Media.Mode.Normal;
        }).ConfigureAwait(false);
    }

    private static PhoneAudioOutput? OutputOf(AudioDeviceType type) => type switch
    {
        AudioDeviceType.BuiltinEarpiece => PhoneAudioOutput.Earpiece,
        AudioDeviceType.BuiltinSpeaker => PhoneAudioOutput.Speaker,
        AudioDeviceType.BluetoothSco => PhoneAudioOutput.Bluetooth,
        AudioDeviceType.BleHeadset => PhoneAudioOutput.Bluetooth,
        _ => null,
    };

    private static bool BluetoothConnected()
    {
        var manager = Manager;
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            return manager.AvailableCommunicationDevices.Any(device => OutputOf(device.Type) == PhoneAudioOutput.Bluetooth);
        }

        return manager.GetDevices(GetDevicesTargets.Outputs)?.Any(device => device.Type == AudioDeviceType.BluetoothSco) == true;
    }

    // Before Android 12 the output of a call is chosen with the speakerphone and Bluetooth SCO switches, obsolete since.
#pragma warning disable CS0618, CA1422
    private static bool SelectBefore12(AudioManager manager, PhoneAudioOutput output)
    {
        switch (output)
        {
            case PhoneAudioOutput.Bluetooth:
                if (!manager.IsBluetoothScoAvailableOffCall)
                {
                    return false;
                }

                manager.SpeakerphoneOn = false;
                manager.StartBluetoothSco();
                manager.BluetoothScoOn = true;
                return true;
            case PhoneAudioOutput.Speaker:
                manager.BluetoothScoOn = false;
                manager.StopBluetoothSco();
                manager.SpeakerphoneOn = true;
                return true;
            default:
                manager.BluetoothScoOn = false;
                manager.StopBluetoothSco();
                manager.SpeakerphoneOn = false;
                return true;
        }
    }
#pragma warning restore CS0618, CA1422
}
