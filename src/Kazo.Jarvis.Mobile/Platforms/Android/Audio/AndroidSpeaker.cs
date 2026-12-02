using Android.Content;
using Android.Media;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using AudioEncoding = Android.Media.Encoding;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The speaker on Android (ADR 0029, section 9): each sentence goes into an <c>AudioTrack</c> of its own, played until
/// its last frame or until it is stopped. During a call in telecommunication mode it plays as voice communication, on
/// the output chosen for the call; otherwise as the voice of an assistant.
/// <para>
/// Each sentence is logged with its usage, the device Android routed it to and the volume of its stream: a voice
/// nobody hears is most often a volume at zero or a route to a device that is not the one expected.
/// </para>
/// </summary>
public sealed partial class AndroidSpeaker : IPhoneSpeaker
{
    /// <summary>What a sentence may take beyond its length before the phone gives it up (a track that never advances).</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(3);

    private readonly AndroidCallAudio call;
    private readonly ILogger<AndroidSpeaker> logger;
    private CancellationTokenSource? playing;

    /// <summary>Creates the speaker.</summary>
    /// <param name="call">The audio of the call, for the mode to play in.</param>
    /// <param name="logger">Logs each sentence.</param>
    public AndroidSpeaker(AndroidCallAudio call, ILogger<AndroidSpeaker> logger)
    {
        this.call = call;
        this.logger = logger;
    }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

    /// <inheritdoc />
    public async Task<bool> PlayAsync(PhoneVoiceClip clip, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (clip.Pcm.Length < 2)
        {
            return true;
        }

        using var current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Interlocked.Exchange(ref playing, current)?.Cancel();
        try
        {
            return await Task.Run(() => Play(clip, current.Token), CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.CompareExchange(ref playing, null, current);
        }
    }

    /// <inheritdoc />
    public void Stop()
    {
        try
        {
            Volatile.Read(ref playing)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The sentence ended at the same moment.
        }
    }

    private bool Play(PhoneVoiceClip clip, CancellationToken token)
    {
        var usage = call.InCommunication ? AudioUsageKind.VoiceCommunication
            : OperatingSystem.IsAndroidVersionAtLeast(26) ? AudioUsageKind.Assistant
            : AudioUsageKind.Media;
        var attributes = new AudioAttributes.Builder().SetUsage(usage)!.SetContentType(AudioContentType.Speech)!.Build()!;
        var format = new AudioFormat.Builder().SetEncoding(AudioEncoding.Pcm16bit)!.SetSampleRate(clip.SampleRate)!.SetChannelMask(ChannelOut.Mono)!.Build()!;
        var track = new AudioTrack.Builder()
            .SetAudioAttributes(attributes)!
            .SetAudioFormat(format)!
            .SetBufferSizeInBytes(clip.Pcm.Length)!
            .SetTransferMode(AudioTrackMode.Static)!
            .Build();
        try
        {
            if (track.State == AudioTrackState.Uninitialized)
            {
                LogCannotPlay(clip.Id, $"the AudioTrack is {track.State} after creation ({clip.Pcm.Length} bytes at {clip.SampleRate} Hz, usage {usage})");
                return false;
            }

            var written = track.Write(clip.Pcm, 0, clip.Pcm.Length);
            if (written < 0)
            {
                LogCannotPlay(clip.Id, $"AudioTrack.Write gave the error {written}");
                return false;
            }

            track.Play();
            LogPlaying(clip.Id, usage, clip.SampleRate, written, clip.Pcm.Length, Describe(track), Volume(usage));
            var frames = written / 2;
            var deadline = System.Diagnostics.Stopwatch.GetTimestamp();
            var longest = clip.Duration + Margin;

            // The track says where it is; the sentence is over at its last frame.
            while (track.PlaybackHeadPosition < frames)
            {
                if (token.WaitHandle.WaitOne(20))
                {
                    return false;
                }

                if (track.PlayState != PlayState.Playing)
                {
                    LogCannotPlay(clip.Id, $"the AudioTrack went {track.PlayState} at frame {track.PlaybackHeadPosition} of {frames}");
                    break;
                }

                // A track that never reaches its end (a route lost on the way) would hold every sentence after it.
                if (System.Diagnostics.Stopwatch.GetElapsedTime(deadline) > longest)
                {
                    LogCannotPlay(clip.Id, $"the AudioTrack is still at frame {track.PlaybackHeadPosition} of {frames} after {longest.TotalSeconds:F1} s: given up");
                    return false;
                }
            }

            return true;
        }
        finally
        {
            try
            {
                track.Stop();
            }
            catch (Java.Lang.IllegalStateException)
            {
                // Already stopped.
            }

            track.Release();
        }
    }

    // Where Android sends the sound: the earpiece, the speaker, a Bluetooth headset, the car.
    private static string Describe(AudioTrack track)
    {
        try
        {
            return OperatingSystem.IsAndroidVersionAtLeast(23) && track.RoutedDevice is { } device
                ? $"{device.Type} « {device.ProductName} »"
                : "a device not known yet";
        }
        catch (Java.Lang.Exception)
        {
            return "an unknown device";
        }
    }

    // The volume of the stream the usage plays on: a voice at zero plays to the end and nobody hears it.
    private static string Volume(AudioUsageKind usage)
    {
        try
        {
            if (Platform.AppContext.GetSystemService(Context.AudioService) is not AudioManager manager)
            {
                return "unknown";
            }

            var stream = usage == AudioUsageKind.VoiceCommunication ? global::Android.Media.Stream.VoiceCall : global::Android.Media.Stream.Music;
            return $"{manager.GetStreamVolume(stream)} of {manager.GetStreamMaxVolume(stream)} on {stream}, audio mode {manager.Mode}";
        }
        catch (Java.Lang.Exception)
        {
            return "unknown";
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sentence {Clip} plays: usage {Usage}, {SampleRate} Hz, {Written} of {Bytes} bytes written, routed to {Device}, volume {Volume}.")]
    private partial void LogPlaying(Guid clip, AudioUsageKind usage, int sampleRate, int written, int bytes, string device, string volume);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sentence {Clip} cannot play: {Reason}.")]
    private partial void LogCannotPlay(Guid clip, string reason);
}
