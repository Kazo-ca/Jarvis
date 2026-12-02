using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.JSInterop;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;

/// <summary>The speaker in a browser (ADR 0029, section 9): Web Audio plays one sentence at a time.</summary>
public sealed class BrowserSpeaker : IPhoneSpeaker
{
    private readonly BrowserAudio audio;

    /// <summary>Creates the speaker.</summary>
    /// <param name="audio">The module of the page.</param>
    public BrowserSpeaker(BrowserAudio audio)
    {
        this.audio = audio;
    }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => audio.CheckAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<bool> PlayAsync(PhoneVoiceClip clip, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var module = await audio.ModuleAsync(cancellationToken).ConfigureAwait(false);
        using var stopping = cancellationToken.Register(Stop);
        try
        {
            // No token on the call itself: a cancelled wait would leave the sound playing; Stop ends it instead.
            return await module.InvokeAsync<bool>("play", CancellationToken.None, clip.Pcm, clip.SampleRate).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Stop() => _ = StopAsync();

    private async Task StopAsync()
    {
        try
        {
            var module = await audio.ModuleAsync().ConfigureAwait(false);
            await module.InvokeVoidAsync("stop").ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or TaskCanceledException)
        {
            // Nothing playing any more.
        }
    }
}
