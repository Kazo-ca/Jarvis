using Android.Media;
using Android.Media.Audiofx;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using AudioEncoding = Android.Media.Encoding;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The microphone on Android (ADR 0029, section 9): <c>AudioRecord</c> at 16 kHz, mono, 16-bit, read in blocks of
/// 100 ms on a thread of its own. The permission <c>RECORD_AUDIO</c> is asked at the first opening. During a call in
/// telecommunication mode it opens as <c>VOICE_COMMUNICATION</c>, with the phone's echo cancellation; otherwise as
/// <c>VOICE_RECOGNITION</c>.
/// <para>
/// Each opening and each closing is logged with what a test needs to tell a silent microphone from a lost stream: the
/// permission, the source, the device Android routed it to, the bytes read and the loudest sample.
/// </para>
/// </summary>
public sealed partial class AndroidMicrophone : IPhoneMicrophone
{
    private const int SampleRate = 16_000;
    private const int BlockBytes = SampleRate * 2 / 10;

    private readonly AndroidCallAudio call;
    private readonly ILogger<AndroidMicrophone> logger;

    /// <summary>Creates the microphone.</summary>
    /// <param name="call">The audio of the call, for the mode to open in.</param>
    /// <param name="logger">Logs each opening and closing.</param>
    public AndroidMicrophone(AndroidCallAudio call, ILogger<AndroidMicrophone> logger)
    {
        this.call = call;
        this.logger = logger;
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
        var (before, status) = await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var current = await Permissions.CheckStatusAsync<Permissions.Microphone>().ConfigureAwait(true);
            return (current, current == PermissionStatus.Granted ? current : await Permissions.RequestAsync<Permissions.Microphone>().ConfigureAwait(true));
        }).ConfigureAwait(false);
        if (status != PermissionStatus.Granted)
        {
            LogPermissionRefused(before, status);
            throw new NativeUnavailableException(NativeReasons.PermissionDenied);
        }

        var minimum = AudioRecord.GetMinBufferSize(SampleRate, ChannelIn.Mono, AudioEncoding.Pcm16bit);
        if (minimum <= 0)
        {
            LogCannotOpen($"Android gives no buffer size for 16 kHz mono 16-bit (code {minimum})");
            throw new NativeUnavailableException(NativeReasons.NoDevice);
        }

        var source = call.InCommunication ? AudioSource.VoiceCommunication : AudioSource.VoiceRecognition;
        var record = new AudioRecord(source, SampleRate, ChannelIn.Mono, AudioEncoding.Pcm16bit, Math.Max(minimum, BlockBytes * 4));
        if (record.State != State.Initialized)
        {
            LogCannotOpen($"AudioRecord with source {source} is {record.State} after creation");
            record.Release();
            throw new NativeUnavailableException(NativeReasons.NoDevice);
        }

        try
        {
            record.StartRecording();
        }
        catch (Java.Lang.IllegalStateException exception)
        {
            LogCannotOpen($"AudioRecord refused to start: {exception.Message}");
            record.Release();
            throw new NativeUnavailableException(NativeAvailability.Unavailable(NativeReasons.NoDevice), exception);
        }

        // Android may create the recorder and still not record: another app holds the microphone (a phone call).
        if (record.RecordingState != RecordState.Recording)
        {
            LogCannotOpen($"AudioRecord is {record.RecordingState} after starting: another app may hold the microphone");
            record.Release();
            throw new NativeUnavailableException(NativeReasons.NoDevice);
        }

        LogOpened(source, minimum, call.Mode?.ToString() ?? "no call", Describe(record), AcousticEchoCanceler.IsAvailable, before);
        return new Capture(record, logger);
    }

    // Where Android took the sound from: the built-in microphone, a Bluetooth headset, the car.
    private static string Describe(AudioRecord record)
    {
        try
        {
            return OperatingSystem.IsAndroidVersionAtLeast(23) && record.RoutedDevice is { } device
                ? $"{device.Type} « {device.ProductName} »"
                : "unknown device";
        }
        catch (Java.Lang.Exception)
        {
            return "unknown device";
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The microphone permission is refused (before asking: {Before}; after: {After}). Android asks only twice: after that it is given in the settings of the app.")]
    private partial void LogPermissionRefused(PermissionStatus before, PermissionStatus after);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The microphone cannot open: {Reason}.")]
    private partial void LogCannotOpen(string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "The microphone is open: source {Source}, 16 kHz mono 16-bit, smallest buffer {Buffer} bytes, call audio mode {Mode}, routed to {Device}, echo canceller available: {Echo}, permission before: {Permission}.")]
    private partial void LogOpened(AudioSource source, int buffer, string mode, string device, bool echo, PermissionStatus permission);

    [LoggerMessage(Level = LogLevel.Information, Message = "The microphone is closed after {Seconds:F1} s: {Bytes} bytes read ({Expected} expected at 32 000 per second), loudest sample {Peak} of 32767{Verdict}.")]
    private static partial void LogClosed(ILogger logger, double seconds, long bytes, long expected, int peak, string verdict);

    [LoggerMessage(Level = LogLevel.Error, Message = "The microphone stopped by itself: AudioRecord.Read gave the error {Code} after {Bytes} bytes.")]
    private static partial void LogReadFailed(ILogger logger, int code, long bytes);

    /// <summary>One opening: a thread reads the blocks until it is stopped.</summary>
    private sealed class Capture : PhoneCaptureBase
    {
        private readonly AudioRecord record;
        private readonly ILogger logger;
        private readonly Thread reader;
        private readonly long started = System.Diagnostics.Stopwatch.GetTimestamp();
        private volatile bool running = true;
        private long bytes;
        private int peak;

        public Capture(AudioRecord record, ILogger logger)
        {
            this.record = record;
            this.logger = logger;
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
            var seconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds;
            var read = Interlocked.Read(ref bytes);
            var loudest = Volatile.Read(ref peak);
            var verdict = read == 0 ? ": NOTHING was read"
                : loudest < 50 ? ": SILENCE, the microphone gives no sound (muted, blocked by Android, or held by another app)"
                : string.Empty;
            LogClosed(logger, seconds, read, (long)(seconds * SampleRate * 2), loudest, verdict);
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
                    Interlocked.Add(ref bytes, read);
                    Note(block.AsSpan(0, read));
                    Write(block[..read]);
                }
                else if (read < 0)
                {
                    // An error of the device: the capture ends; the PC's guard ends the listening.
                    LogReadFailed(logger, read, Interlocked.Read(ref bytes));
                    return;
                }
            }
        }

        private void Note(ReadOnlySpan<byte> block)
        {
            var loudest = peak;
            for (var index = 0; index + 1 < block.Length; index += 2)
            {
                var sample = Math.Abs((int)(short)(block[index] | (block[index + 1] << 8)));
                if (sample > loudest)
                {
                    loudest = sample;
                }
            }

            Volatile.Write(ref peak, loudest);
        }
    }
}
