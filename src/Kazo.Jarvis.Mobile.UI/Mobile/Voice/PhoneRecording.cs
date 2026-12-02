using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Voice;

/// <summary>
/// A message recorded on the phone (ADR 0029, section 1): the blocks of the microphone are kept until "Send" makes a
/// WAV of them, or "Cancel" throws them away. The microphone closes by itself after <see cref="Longest"/>.
/// </summary>
public sealed class PhoneRecording : IAsyncDisposable
{
    /// <summary>The longest recording. Provisional (ADR 0029, section 1).</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    private const int BytesPerSecond = 16_000 * 2;

    private readonly IPhoneCapture capture;
    private readonly MemoryStream pcm = new();
    private readonly Task reading;
    private readonly Lock gate = new();

    private PhoneRecording(IPhoneCapture capture)
    {
        this.capture = capture;
        reading = Task.Run(ReadAsync);
    }

    /// <summary>Raised when the length grows or the recording stops by itself; on any thread.</summary>
    public event Action? Changed;

    /// <summary>The length recorded so far.</summary>
    public TimeSpan Length
    {
        get
        {
            lock (gate)
            {
                return TimeSpan.FromSeconds((double)pcm.Length / BytesPerSecond);
            }
        }
    }

    /// <summary>Whether the microphone still records.</summary>
    public bool Recording { get; private set; } = true;

    /// <summary>Opens the microphone and starts recording.</summary>
    /// <param name="microphone">The microphone of the phone.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    /// <returns>The recording.</returns>
    /// <exception cref="NativeUnavailableException">The microphone cannot be used.</exception>
    public static async Task<PhoneRecording> StartAsync(IPhoneMicrophone microphone, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(microphone);
        return new PhoneRecording(await microphone.StartAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>"Send": the microphone closes and the recording becomes a WAV (<see cref="PhoneWav"/>).</summary>
    /// <returns>The file.</returns>
    public async Task<byte[]> FinishAsync()
    {
        await capture.StopAsync().ConfigureAwait(false);
        await reading.ConfigureAwait(false);
        lock (gate)
        {
            return PhoneWav.Write(pcm.GetBuffer().AsSpan(0, (int)pcm.Length));
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await capture.DisposeAsync().ConfigureAwait(false);
        await reading.ConfigureAwait(false);
        await pcm.DisposeAsync().ConfigureAwait(false);
    }

    private async Task ReadAsync()
    {
        var longest = (long)(Longest.TotalSeconds * BytesPerSecond);
        await foreach (var block in capture.Blocks.ReadAllAsync().ConfigureAwait(false))
        {
            bool full;
            lock (gate)
            {
                var room = (int)Math.Max(0, longest - pcm.Length);
                pcm.Write(block, 0, Math.Min(room, block.Length));
                full = pcm.Length >= longest;
            }

            Changed?.Invoke();
            if (full)
            {
                // Sixty seconds: the microphone closes, the recording waits for "Send" or "Cancel".
                await capture.StopAsync().ConfigureAwait(false);
            }
        }

        Recording = false;
        Changed?.Invoke();
    }
}
