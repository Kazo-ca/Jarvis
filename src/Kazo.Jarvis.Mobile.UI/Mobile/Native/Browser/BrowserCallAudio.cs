namespace Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;

/// <summary>
/// A browser does not choose the output of a call nor switch to telecommunication (ADR 0029, section 9): the outputs
/// are greyed out with the reason, and the call plays where the browser plays.
/// </summary>
public sealed class BrowserCallAudio : IPhoneCallAudio
{
    // A browser never tells: nothing outside the page ends its call nor moves its sound.
#pragma warning disable CS0067
    /// <inheritdoc />
    public event Action? EndedOutside;

    /// <inheritdoc />
    public event Action? OutputsChanged;
#pragma warning restore CS0067

    /// <inheritdoc />
    public PhoneAudioOutput? Current => null;

    /// <inheritdoc />
    public PhoneCallAudioMode? Mode => null;

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(NativeAvailability.Unavailable(NativeReasons.NotSupported));

    /// <inheritdoc />
    public Task<IReadOnlyList<PhoneAudioOutput>> ListOutputsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PhoneAudioOutput>>([]);

    /// <inheritdoc />
    public Task EnterCallAsync(PhoneCallAudioMode mode, PhoneAudioOutput output, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<bool> SelectOutputAsync(PhoneAudioOutput output, CancellationToken cancellationToken = default) => Task.FromResult(false);

    /// <inheritdoc />
    public Task LeaveCallAsync() => Task.CompletedTask;
}
