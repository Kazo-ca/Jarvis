using Android.Media;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using AudioEncoding = Android.Media.Encoding;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The speaker on Android (ADR 0029, section 9): each sentence goes into an <c>AudioTrack</c> of its own, played until
/// its last frame or until it is stopped. During a call in telecommunication mode it plays as voice communication, on
/// the output chosen for the call; otherwise as the voice of an assistant.
/// </summary>
public sealed class AndroidSpeaker : IPhoneSpeaker
{
    private readonly AndroidCallAudio call;
    private CancellationTokenSource? playing;

    /// <summary>Creates the speaker.</summary>
    /// <param name="call">The audio of the call, for the mode to play in.</param>
    public AndroidSpeaker(AndroidCallAudio call)
    {
        this.call = call;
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
            track.Write(clip.Pcm, 0, clip.Pcm.Length);
            track.Play();
            var frames = clip.Pcm.Length / 2;

            // The track says where it is; the sentence is over at its last frame.
            while (track.PlaybackHeadPosition < frames)
            {
                if (token.WaitHandle.WaitOne(20))
                {
                    return false;
                }

                if (track.PlayState != PlayState.Playing)
                {
                    break;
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
}
