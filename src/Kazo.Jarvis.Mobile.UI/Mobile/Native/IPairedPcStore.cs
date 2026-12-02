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
/// <param name="Address">The address of its phone server, without path: the first one tried.</param>
/// <param name="Token">The token of this phone, given by the PC at pairing.</param>
/// <param name="Fingerprint">The SHA-256 of the certificate of the PC, in hexadecimal; <see langword="null"/> without HTTPS (the test host).</param>
/// <param name="Name">The name of the PC, as it said at pairing.</param>
public sealed record PairedPc(Uri Address, string Token, string? Fingerprint, string Name)
{
    /// <summary>The most addresses kept for one PC.</summary>
    public const int MostAddresses = 8;

    /// <summary>
    /// The other addresses of the same PC (US4.11): the rest of the code QR (the VPN after the local network), the ones
    /// the PC said later, and the ones typed by the user. The link tries the next one when one does not answer.
    /// </summary>
    public IReadOnlyList<Uri> Others { get; init; } = [];

    /// <summary>Every address, the first one first, without repeats.</summary>
    public IReadOnlyList<Uri> Addresses => [.. new[] { Address }.Concat(Others ?? []).Distinct().Take(MostAddresses)];

    /// <summary>The same PC with <paramref name="more"/> added after its addresses; the same instance when none is new.</summary>
    /// <param name="more">Addresses said by the PC or typed.</param>
    /// <returns>The PC, with at most <see cref="MostAddresses"/> addresses.</returns>
    public PairedPc With(IEnumerable<Uri> more)
    {
        ArgumentNullException.ThrowIfNull(more);
        var known = Addresses;
        var added = more.Where(address => !known.Contains(address)).Distinct().ToList();
        return added.Count == 0 || known.Count >= MostAddresses
            ? this
            : this with { Others = [.. known.Skip(1).Concat(added).Take(MostAddresses - 1)] };
    }

    /// <summary>The same PC without <paramref name="address"/>; the last address is never removed.</summary>
    /// <param name="address">The address to forget.</param>
    /// <returns>The PC.</returns>
    public PairedPc Without(Uri address)
    {
        var rest = Addresses.Where(known => known != address).ToList();
        return rest.Count == 0 ? this : this with { Address = rest[0], Others = [.. rest.Skip(1)] };
    }
}
