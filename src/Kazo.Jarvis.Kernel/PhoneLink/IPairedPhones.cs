namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// The phones allowed to reach the PC (ADR 0028, section 3; US4.2, US4.3): each has its own token, given when it is
/// paired. The hub asks this contract before it answers anything. The pairing work item gives the real one (tokens in
/// the vault); the Web test host has one simulated phone.
/// </summary>
public interface IPairedPhones
{
    /// <summary>Finds the phone a token belongs to.</summary>
    /// <param name="token">The token received, possibly empty.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The name of the phone, or <see langword="null"/> when the token opens nothing.</returns>
    ValueTask<string?> FindAsync(string? token, CancellationToken cancellationToken = default);
}
