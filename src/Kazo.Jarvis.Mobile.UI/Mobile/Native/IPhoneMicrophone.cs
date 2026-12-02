using System.Threading.Channels;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// The microphone of the phone (ADR 0029, section 9): signed 16-bit little-endian PCM, 16 kHz, mono, in blocks of
/// about 100 ms. The same capture serves the recording (made into a WAV) and the live call (sent as it comes).
/// Implemented by the Android host (<c>AudioRecord</c>), by the browser (JavaScript) and simulated by the Web host.
/// </summary>
public interface IPhoneMicrophone
{
    /// <summary>Whether the microphone can be used, without asking anything of the user.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The availability.</returns>
    Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens the microphone; asks the permission the first time.</summary>
    /// <param name="cancellationToken">Cancels the opening.</param>
    /// <returns>The capture; stop it to close the microphone.</returns>
    /// <exception cref="NativeUnavailableException">The microphone cannot be used; its reason says why.</exception>
    Task<IPhoneCapture> StartAsync(CancellationToken cancellationToken = default);
}

/// <summary>One opening of the microphone.</summary>
public interface IPhoneCapture : IAsyncDisposable
{
    /// <summary>The blocks, as they come; completed once stopped.</summary>
    ChannelReader<byte[]> Blocks { get; }

    /// <summary>Closes the microphone; <see cref="Blocks"/> completes after the last block.</summary>
    /// <returns>When it is closed.</returns>
    Task StopAsync();
}

/// <summary>A capture whose blocks are written by a platform: the common part of the implementations.</summary>
public abstract class PhoneCaptureBase : IPhoneCapture
{
    private readonly Channel<byte[]> blocks = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private int stopped;

    /// <inheritdoc />
    public ChannelReader<byte[]> Blocks => blocks.Reader;

    /// <inheritdoc />
    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref stopped, 1) == 1)
        {
            return;
        }

        try
        {
            await CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            blocks.Writer.TryComplete();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>Gives a block of PCM; ignored once stopped.</summary>
    /// <param name="block">Signed 16-bit PCM, 16 kHz, mono.</param>
    protected void Write(byte[] block)
    {
        if (Volatile.Read(ref stopped) == 0 && block is { Length: > 0 })
        {
            blocks.Writer.TryWrite(block);
        }
    }

    /// <summary>Closes the platform's microphone.</summary>
    /// <returns>When it is closed.</returns>
    protected abstract Task CloseAsync();
}
