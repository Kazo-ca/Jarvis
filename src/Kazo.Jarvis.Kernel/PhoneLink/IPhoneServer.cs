namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// The PC server the phones reach (ADR 0028, section 3): a native service of the host, distinct from the local server
/// of the hooks. It listens only while <see cref="PhoneServerOptions.Open"/> is set, on the local network and the VPN,
/// and refuses any caller from a public address. A port already taken is told by <see cref="Status"/>, it never stops
/// Jarvis.
/// </summary>
public interface IPhoneServer
{
    /// <summary>Raised when <see cref="Status"/> changes.</summary>
    event Action? Changed;

    /// <summary>Whether the server listens, where, and the certificate the phones pin.</summary>
    PhoneServerStatus Status { get; }
}

/// <summary>The state of the phone server.</summary>
/// <param name="Listening">Whether it accepts phones.</param>
/// <param name="Port">The port it listens on, or the port asked when it does not listen.</param>
/// <param name="Addresses">The addresses a phone can use, best first (local network, then VPN); empty when it does not listen.</param>
/// <param name="Fingerprint">The SHA-256 of its certificate, in hexadecimal, or <see langword="null"/> without HTTPS (the test host).</param>
/// <param name="Problem">Why it does not listen when it should; never shown as is without a sentence around.</param>
public sealed record PhoneServerStatus(bool Listening, int Port, IReadOnlyList<Uri> Addresses, string? Fingerprint, string? Problem = null)
{
    /// <summary>A closed server.</summary>
    /// <param name="port">The port asked.</param>
    /// <returns>The state.</returns>
    public static PhoneServerStatus Closed(int port) => new(false, port, [], null);
}
