using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// The simulated microphone of the phone (ADR 0029, section 9): a quiet hum in blocks of 100 ms, in real time, until it
/// is stopped. Opening it makes the simulated detector of the PC "hear speech" for a moment, so a turn of the call
/// ends by itself as with a real voice; a recording simply holds the hum, which the simulated Whisper turns into the
/// usual request.
/// </summary>
public sealed class SimulatedPhoneMicrophone : IPhoneMicrophone
{
    private const int BlockSamples = 1_600;

    private readonly SimulatedVoiceActivity voice;

    /// <summary>Creates the microphone.</summary>
    /// <param name="voice">The simulated detector of the PC.</param>
    public SimulatedPhoneMicrophone(SimulatedVoiceActivity voice)
    {
        this.voice = voice;
    }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

    /// <inheritdoc />
    public Task<IPhoneCapture> StartAsync(CancellationToken cancellationToken = default)
    {
        voice.SayPhrase();
        return Task.FromResult<IPhoneCapture>(new Capture());
    }

    private sealed class Capture : PhoneCaptureBase
    {
        private readonly CancellationTokenSource stop = new();
        private readonly Task running;

        public Capture()
        {
            running = Task.Run(RunAsync);
        }

        protected override async Task CloseAsync()
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await running.ConfigureAwait(false);
            stop.Dispose();
        }

        private async Task RunAsync()
        {
            var samples = new float[BlockSamples];
            var at = 0L;
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            try
            {
                while (await timer.WaitForNextTickAsync(stop.Token).ConfigureAwait(false))
                {
                    for (var i = 0; i < samples.Length; i++, at++)
                    {
                        samples[i] = (float)(0.2 * Math.Sin(2 * Math.PI * 220 * at / 16_000.0));
                    }

                    Write(PhonePcm.FromSamples(samples));
                }
            }
            catch (OperationCanceledException)
            {
                // Stopped.
            }
        }
    }
}

/// <summary>The simulated speaker of the phone: a sentence "plays" for a short time and is counted.</summary>
public sealed class SimulatedPhoneSpeaker : IPhoneSpeaker
{
    /// <summary>The longest a simulated sentence plays, so a test never waits long.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMilliseconds(500);

    private CancellationTokenSource? playing;

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

    /// <inheritdoc />
    public async Task<bool> PlayAsync(PhoneVoiceClip clip, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);
        using var current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Interlocked.Exchange(ref playing, current)?.Cancel();
        try
        {
            await Task.Delay(clip.Duration < Longest ? clip.Duration : Longest, current.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            Interlocked.CompareExchange(ref playing, null, current);
        }
    }

    /// <inheritdoc />
    public void Stop() => Volatile.Read(ref playing)?.Cancel();
}

/// <summary>The simulated audio of a call: every output is usable and the one chosen is kept, as on a phone.</summary>
public sealed class SimulatedPhoneCallAudio : IPhoneCallAudio
{
    /// <inheritdoc />
    public event Action? EndedOutside;

    /// <inheritdoc />
    public event Action? OutputsChanged;

    /// <inheritdoc />
    public PhoneAudioOutput? Current { get; private set; }

    /// <inheritdoc />
    public PhoneCallAudioMode? Mode { get; private set; }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

    /// <inheritdoc />
    public Task<IReadOnlyList<PhoneAudioOutput>> ListOutputsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PhoneAudioOutput>>(Enum.GetValues<PhoneAudioOutput>());

    /// <inheritdoc />
    public Task EnterCallAsync(PhoneCallAudioMode mode, PhoneAudioOutput output, CancellationToken cancellationToken = default)
    {
        (Mode, Current) = (mode, output);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool> SelectOutputAsync(PhoneAudioOutput output, CancellationToken cancellationToken = default)
    {
        if (Current is null)
        {
            return Task.FromResult(false);
        }

        Current = output;
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task LeaveCallAsync()
    {
        (Mode, Current) = (null, null);
        return Task.CompletedTask;
    }

    /// <summary>For the tests: the car hangs up (ADR 0029, section 4), as Android would tell a declared call.</summary>
    public void HangUpOutside()
    {
        if (Mode is null)
        {
            return;
        }

        (Mode, Current) = (null, null);
        EndedOutside?.Invoke();
    }

    /// <summary>For the tests: a Bluetooth device takes the call, as the car does when it connects.</summary>
    public void MoveToBluetooth()
    {
        if (Mode is null)
        {
            return;
        }

        Current = PhoneAudioOutput.Bluetooth;
        OutputsChanged?.Invoke();
    }
}
