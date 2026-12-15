namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// The phones allowed to reach the PC (ADR 0028, section 3; US4.2, US4.3): each has its own token, given when it is
/// paired. The hub asks this contract before it answers anything, and closes the links of a phone when it is revoked.
/// </summary>
public interface IPairedPhones
{
    /// <summary>Raised with the identity of a phone that was just revoked: its links must close at once.</summary>
    event Action<string>? Revoked;

    /// <summary>
    /// The name a paired phone gave when it was paired, for a log that outlives the link (ADR 0032, section 7).
    /// </summary>
    /// <param name="id">Its identity (<see cref="PhoneIdentity.Id"/>).</param>
    /// <returns>The name, or <see langword="null"/> when no paired phone has this identity.</returns>
    string? NameOf(string id) => null;

    /// <summary>Finds the phone a token belongs to, and notes that it was seen.</summary>
    /// <param name="token">The token received, possibly empty.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The phone, or <see langword="null"/> when the token opens nothing.</returns>
    ValueTask<PhoneIdentity?> FindAsync(string? token, CancellationToken cancellationToken = default);
}

/// <summary>A paired phone.</summary>
/// <param name="Id">Its identity, never shown.</param>
/// <param name="Name">The name it gave when it was paired.</param>
public sealed record PhoneIdentity(string Id, string Name);
