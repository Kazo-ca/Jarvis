using Android.Media;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Maui.ApplicationModel;
using AudioEncoding = Android.Media.Encoding;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The microphone on Android (ADR 0029, section 9): <c>AudioRecord</c> at 16 kHz, mono, 16-bit, read in blocks of
/// 100 ms on a thread of its own. The permission <c>RECORD_AUDIO</c> is asked at the first opening. During a call in
/// telecommunication mode it opens as <c>VOICE_COMMUNICATION</c>, with the phone's echo cancellation; otherwise as
/// <c>VOICE_RECOGNITION</c>.
/// </summary>
public sealed class AndroidMicrophone : IPhoneMicrophone
{
    private const int SampleRate = 16_000;
    private const int BlockBytes = SampleRate * 2 / 10;

    private readonly AndroidCallAudio call;

    /// <summary>Creates the microphone.</summary>
    /// <param name="call">The audio of the call, for the mode to open in.</param>
    public AndroidMicrophone(AndroidCallAudio call)
    {
        this.call = call;
    }

    /// <inheritdoc />
    public async Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default)
    {
        // Not asked yet is fine: the first tap asks. Only a phone without a microphone is unavailable here.
        var hasMicrophone = Platform.AppContext.PackageManager?.HasSystemFeature(global::Android.Content.PM.PackageManager.FeatureMicrophone) ?? true;
        return await Task.FromResult(hasMicrophone ? NativeAvailability.Available : NativeAvailability.Unavailable(NativeReasons.NoDevice)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IPhoneCapture> StartAsync(CancellationToken cancellationToken = default)
    {
        var status = await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var current = await Permissions.CheckStatusAsync<Permissions.Microphone>().ConfigureAwait(true);
            return current == PermissionStatus.Granted ? current : await Permissions.RequestAsync<Permissions.Microphone>().ConfigureAwait(true);
        }).ConfigureAwait(false);
        if (status != PermissionStatus.Granted)
        {
            throw new NativeUnavailableException(NativeReasons.PermissionDenied);
        }

        var minimum = AudioRecord.GetMinBufferSize(SampleRate, ChannelIn.Mono, AudioEncoding.Pcm16bit);
        if (minimum <= 0)
        {
            throw new NativeUnavailableException(NativeReasons.NoDevice);
        }

        var source = call.InCommunication ? AudioSource.VoiceCommunication : AudioSource.VoiceRecognition;
        var record = new AudioRecord(source, SampleRate, ChannelIn.Mono, AudioEncoding.Pcm16bit, Math.Max(minimum, BlockBytes * 4));
        if (record.State != State.Initialized)
        {
            record.Release();
            throw new NativeUnavailableException(NativeReasons.NoDevice);
        }

        try
        {
            record.StartRecording();
        }
        catch (Java.Lang.IllegalStateException exception)
        {
            record.Release();
            throw new NativeUnavailableException(NativeAvailability.Unavailable(NativeReasons.NoDevice), exception);
        }

        return new Capture(record);
    }

    /// <summary>One opening: a thread reads the blocks until it is stopped.</summary>
    private sealed class Capture : PhoneCaptureBase
    {
        private readonly AudioRecord record;
        private readonly Thread reader;
        private volatile bool running = true;

        public Capture(AudioRecord record)
        {
            this.record = record;
            reader = new Thread(Read) { IsBackground = true, Name = "Jarvis microphone" };
            reader.Start();
        }

        protected override Task CloseAsync()
        {
            running = false;
            reader.Join(TimeSpan.FromSeconds(1));
            try
            {
                record.Stop();
            }
            catch (Java.Lang.IllegalStateException)
            {
                // Never started or already stopped.
            }

            record.Release();
            return Task.CompletedTask;
        }

        private void Read()
        {
            var block = new byte[BlockBytes];
            while (running)
            {
                var read = record.Read(block, 0, block.Length);
                if (read > 0)
                {
                    Write(block[..read]);
                }
                else if (read < 0)
                {
                    // An error of the device: the capture ends; the PC's guard ends the listening.
                    return;
                }
            }
        }
    }
}
