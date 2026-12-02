using Microsoft.JSInterop;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;

/// <summary>
/// The microphone in a browser (ADR 0029, section 9): <c>getUserMedia</c> and Web Audio, brought down to 16 kHz by the
/// module. The browser asks the permission at the first opening, and gives the microphone only to a page in HTTPS or
/// on <c>localhost</c>.
/// </summary>
public sealed class BrowserMicrophone : IPhoneMicrophone
{
    private readonly BrowserAudio audio;

    /// <summary>Creates the microphone.</summary>
    /// <param name="audio">The module of the page.</param>
    public BrowserMicrophone(BrowserAudio audio)
    {
        this.audio = audio;
    }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => audio.CheckAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IPhoneCapture> StartAsync(CancellationToken cancellationToken = default)
    {
        var module = await audio.ModuleAsync(cancellationToken).ConfigureAwait(false);
        var capture = new Capture(module);
        try
        {
            await capture.OpenAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (JSException exception)
        {
            await capture.DisposeAsync().ConfigureAwait(false);
            var reason = exception.Message.Split('\n')[0].Trim();
            throw new NativeUnavailableException(
                NativeAvailability.Unavailable(reason is NativeReasons.PermissionDenied or NativeReasons.InsecurePage or NativeReasons.NotSupported ? reason : NativeReasons.NoDevice),
                exception);
        }

        return capture;
    }

    /// <summary>One opening: the module calls <see cref="OnBlock"/> for each block.</summary>
    private sealed class Capture(IJSObjectReference module) : PhoneCaptureBase
    {
        private DotNetObjectReference<Capture>? self;
        private int? id;

        public async Task OpenAsync(CancellationToken cancellationToken)
        {
            self = DotNetObjectReference.Create(this);
            id = await module.InvokeAsync<int>("startCapture", cancellationToken, self).ConfigureAwait(false);
        }

        /// <summary>A block from the browser.</summary>
        /// <param name="block">Signed 16-bit PCM, 16 kHz, mono.</param>
        [JSInvokable]
        public void OnBlock(byte[] block) => Write(block);

        protected override async Task CloseAsync()
        {
            try
            {
                if (id is { } open)
                {
                    await module.InvokeVoidAsync("stopCapture", open).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // The page is gone or closed the microphone itself.
            }
            finally
            {
                self?.Dispose();
            }
        }
    }
}
