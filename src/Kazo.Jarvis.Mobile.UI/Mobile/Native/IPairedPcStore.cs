namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// Where the phone keeps the PC it is paired with (US4.2; ADR 0028, section 5, « secure storage of the token »): the
/// secure storage of Android in the MAUI host, memory in the Web test host. One PC at a time.
/// </summary>
public interface IPairedPcStore
{
    /// <summary>Raised after <see cref="SaveAsync"/> or <see cref="ForgetAsync"/>. May come from any thread.</summary>
    event Action? Changed;

    /// <summary>The PC the phone is paired with.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The PC, or <see langword="null"/> when the phone is not paired.</returns>
    ValueTask<PairedPc?> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Keeps a newly paired PC, in place of the last one.</summary>
    /// <param name="pc">The PC.</param>
    /// <param name="cancellationToken">Cancels the saving.</param>
    /// <returns>When it is kept.</returns>
    ValueTask SaveAsync(PairedPc pc, CancellationToken cancellationToken = default);

    /// <summary>Forgets the PC: the phone shows the pairing screen again.</summary>
    /// <param name="cancellationToken">Cancels the removal.</param>
    /// <returns>When it is forgotten.</returns>
    ValueTask ForgetAsync(CancellationToken cancellationToken = default);
}

/// <summary>A PC the phone is paired with.</summary>
/// <param name="Address">The address of its phone server, without path.</param>
/// <param name="Token">The token of this phone, given by the PC at pairing.</param>
/// <param name="Fingerprint">The SHA-256 of the certificate of the PC, in hexadecimal; <see langword="null"/> without HTTPS (the test host).</param>
/// <param name="Name">The name of the PC, as it said at pairing.</param>
public sealed record PairedPc(Uri Address, string Token, string? Fingerprint, string Name);
