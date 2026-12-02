using Android.Content;
using Android.Media;
using Android.Telecom;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The audio of a call on Android (ADR 0029, section 4). In telecommunication mode the call is first declared to
/// Android as a self-managed call (<see cref="JarvisCalls"/>): Android then routes its sound like a phone call, and the
/// car (Android Auto), a Bluetooth headset and the other communication devices see it and can hang it up. When
/// Android refuses (before Android 8, another call going on, no telecom service), the call goes on with the
/// telecommunication audio mode alone (<c>MODE_IN_COMMUNICATION</c>): from Android 12 the output is a communication
/// device, before it the speakerphone and Bluetooth SCO switches. The microphone and the speaker read
/// <see cref="InCommunication"/> to open in the same mode. Every decision is logged, for the tests on a real phone.
/// </summary>
public sealed partial class AndroidCallAudio : IPhoneCallAudio
{
    private readonly ILogger<AndroidCallAudio> logger;
    private JarvisConnection? connection;

    /// <summary>Creates the call audio.</summary>
    /// <param name="logger">Where the decisions are written.</param>
    public AndroidCallAudio(ILogger<AndroidCallAudio> logger)
    {
        this.logger = logger;
        JarvisCalls.Logger = logger;
    }

    /// <inheritdoc />
    public event Action? EndedOutside;

    /// <inheritdoc />
    public event Action? OutputsChanged;

    /// <inheritdoc />
    public PhoneAudioOutput? Current { get; private set; }

    /// <inheritdoc />
    public PhoneCallAudioMode? Mode { get; private set; }

    /// <summary>Whether a call goes on in telecommunication mode.</summary>
    public bool InCommunication => Mode == PhoneCallAudioMode.Communication;

    /// <summary>Whether the call going on is declared to Android (seen by the car).</summary>
    public bool Declared => connection is { Ended: false };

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

        if (connection is { Ended: false } declared && RoutesOf(declared) is { } routes)
        {
            return Task.FromResult(routes);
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
        LogEnter(logger, mode, output, (int)global::Android.OS.Build.VERSION.SdkInt);
        if (mode == PhoneCallAudioMode.Media)
        {
            Current = null;
            return;
        }

        var placed = await JarvisCalls.PlaceAsync(Platform.AppContext, "jarvis", output == PhoneAudioOutput.Speaker, cancellationToken).ConfigureAwait(false);
        if (placed is not null)
        {
            connection = placed;
            placed.EndedOutside += OnEndedOutside;
            placed.RouteChanged += OnRouteChanged;
            LogDeclared(logger);
        }
        else
        {
            // Android routes a declared call itself; without it the app sets the mode.
            await MainThread.InvokeOnMainThreadAsync(() => Manager.Mode = global::Android.Media.Mode.InCommunication).ConfigureAwait(false);
            LogAudioModeOnly(logger);
        }

        // The output wanted, or the earpiece when it is not there (Bluetooth switched off since).
        if (!await SelectOutputAsync(output, cancellationToken).ConfigureAwait(false))
        {
            LogOutputMissing(logger, output);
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
            bool selected;
            if (connection is { Ended: false } declared)
            {
                selected = SelectDeclared(declared, output);
            }
            else if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                var manager = Manager;
                var device = manager.AvailableCommunicationDevices.FirstOrDefault(candidate => OutputOf(candidate.Type) == output);
                selected = device is not null && manager.SetCommunicationDevice(device);
            }
            else
            {
                selected = SelectBefore12(Manager, output);
            }

            LogSelect(logger, output, selected, Declared);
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
        LogLeave(logger, Declared);
        if (connection is { } declared)
        {
            connection = null;
            declared.EndedOutside -= OnEndedOutside;
            declared.RouteChanged -= OnRouteChanged;
            declared.HangUp();
            return;
        }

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

    private void OnEndedOutside()
    {
        if (connection is { } declared)
        {
            declared.EndedOutside -= OnEndedOutside;
            declared.RouteChanged -= OnRouteChanged;
        }

        connection = null;
        (Mode, Current) = (null, null);
        LogEndedOutside(logger);
        EndedOutside?.Invoke();
    }

    private void OnRouteChanged()
    {
        if (connection is { Ended: false } declared && CurrentOf(declared) is { } now)
        {
            Current = now;
        }

        OutputsChanged?.Invoke();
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

    // A declared call is routed by Android: the routes come from its audio state (deprecated in Android 14 for the call
    // endpoints, but still kept up to date), a wired headset standing for the earpiece as in Android's Phone app.
#pragma warning disable CS0618, CA1422
    private static IReadOnlyList<PhoneAudioOutput>? RoutesOf(JarvisConnection declared)
    {
        if (declared.CallAudioState is not { } state)
        {
            return null;
        }

        var mask = state.SupportedRouteMask;
        List<PhoneAudioOutput> outputs = [];
        if ((mask & (CallAudioRoute.Earpiece | CallAudioRoute.WiredHeadset)) != 0)
        {
            outputs.Add(PhoneAudioOutput.Earpiece);
        }

        if ((mask & CallAudioRoute.Speaker) != 0)
        {
            outputs.Add(PhoneAudioOutput.Speaker);
        }

        if ((mask & CallAudioRoute.Bluetooth) != 0)
        {
            outputs.Add(PhoneAudioOutput.Bluetooth);
        }

        return outputs;
    }

    private static PhoneAudioOutput? CurrentOf(JarvisConnection declared) => declared.CallAudioState?.Route switch
    {
        CallAudioRoute.Speaker => PhoneAudioOutput.Speaker,
        CallAudioRoute.Bluetooth => PhoneAudioOutput.Bluetooth,
        CallAudioRoute.Earpiece or CallAudioRoute.WiredHeadset => PhoneAudioOutput.Earpiece,
        _ => null,
    };

    private static bool SelectDeclared(JarvisConnection declared, PhoneAudioOutput output)
    {
        if (RoutesOf(declared) is { } routes && !routes.Contains(output))
        {
            return false;
        }

        declared.SetAudioRoute(output switch
        {
            PhoneAudioOutput.Speaker => CallAudioRoute.Speaker,
            PhoneAudioOutput.Bluetooth => CallAudioRoute.Bluetooth,
            _ => CallAudioRoute.WiredOrEarpiece,
        });
        return true;
    }

    // Before Android 12 the output of a call is chosen with the speakerphone and Bluetooth SCO switches, obsolete since.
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Call audio: entering the call in {Mode} mode on {Output} (Android API {Api}).")]
    private static partial void LogEnter(ILogger logger, PhoneCallAudioMode mode, PhoneAudioOutput output, int api);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call audio: the call is declared to Android; the car and the headsets see it.")]
    private static partial void LogDeclared(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call audio: not declared to Android; MODE_IN_COMMUNICATION set by the app.")]
    private static partial void LogAudioModeOnly(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call audio: {Output} is not usable now; falling back to the earpiece.")]
    private static partial void LogOutputMissing(ILogger logger, PhoneAudioOutput output);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call audio: output {Output} selected {Selected} (declared call {Declared}).")]
    private static partial void LogSelect(ILogger logger, PhoneAudioOutput output, bool selected, bool declared);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call audio: leaving the call (declared call {Declared}).")]
    private static partial void LogLeave(ILogger logger, bool declared);

    [LoggerMessage(Level = LogLevel.Information, Message = "Call audio: the call was ended outside the app; the PC is told.")]
    private static partial void LogEndedOutside(ILogger logger);
}
