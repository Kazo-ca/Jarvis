using Microsoft.JSInterop;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;

/// <summary>The JavaScript module of the browser's microphone and speaker (ADR 0029, section 9), loaded once per page.</summary>
public sealed class BrowserAudio : IAsyncDisposable
{
    /// <summary>Where the module is served from this library.</summary>
    public const string ModulePath = "./_content/Kazo.Jarvis.Mobile.UI/phone-audio.js";

    private readonly IJSRuntime js;
    private readonly SemaphoreSlim loading = new(1, 1);
    private IJSObjectReference? module;

    /// <summary>Creates the access to the module.</summary>
    /// <param name="js">The page's JavaScript.</param>
    public BrowserAudio(IJSRuntime js)
    {
        this.js = js;
    }

    /// <summary>The module, loaded on first use.</summary>
    /// <param name="cancellationToken">Cancels the loading.</param>
    /// <returns>The module.</returns>
    public async Task<IJSObjectReference> ModuleAsync(CancellationToken cancellationToken = default)
    {
        if (module is not null)
        {
            return module;
        }

        await loading.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath).ConfigureAwait(false);
        }
        finally
        {
            loading.Release();
        }
    }

    /// <summary>Whether the browser gives a microphone and Web Audio here.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The availability.</returns>
    public async Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await ModuleAsync(cancellationToken).ConfigureAwait(false);
            var reason = await module.InvokeAsync<string?>("check", cancellationToken).ConfigureAwait(false);
            return reason is null ? NativeAvailability.Available : NativeAvailability.Unavailable(reason);
        }
        catch (JSException)
        {
            return NativeAvailability.Unavailable(NativeReasons.NotSupported);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            try
            {
                await module.DisposeAsync().ConfigureAwait(false);
            }
            catch (JSDisconnectedException)
            {
                // The page is gone.
            }
        }

        loading.Dispose();
    }
}
