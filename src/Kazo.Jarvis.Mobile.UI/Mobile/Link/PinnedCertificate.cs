using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// The check of the certificate of the PC (ADR 0028, section 3): no authority signs it, so the phone trusts the
/// certificate whose SHA-256 it received at pairing, and no other, whatever the address. Used by the pairing request
/// and by the link (HTTP and WebSocket).
/// </summary>
public sealed class PinnedCertificate
{
    /// <summary>How long a connection may take to open before the address counts as unreachable.</summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);

    private readonly string? expected;

    /// <summary>Creates the check.</summary>
    /// <param name="expected">
    /// The fingerprint received in the code QR; <see langword="null"/> when the pairing was typed, in which case the
    /// first certificate seen is taken and kept (<see cref="Seen"/>).
    /// </param>
    public PinnedCertificate(string? expected) => this.expected = expected;

    /// <summary>The fingerprint of the last certificate the PC showed, in hexadecimal.</summary>
    public string? Seen { get; private set; }

    /// <summary>The fingerprint received at pairing, or <see langword="null"/> when the first certificate seen is taken.</summary>
    public string? Expected => expected;

    /// <summary>Whether the last certificate shown was another one than the pinned one: the cause to name in the log.</summary>
    public bool Refused { get; private set; }

    /// <summary>The SHA-256 of a certificate, in hexadecimal, as the PC computes it.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The fingerprint.</returns>
    public static string FingerprintOf(X509Certificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));
    }

    /// <summary>An HTTP handler that applies the check.</summary>
    /// <returns>The handler.</returns>
    public HttpMessageHandler Handler()
    {
        // A browser checks certificates itself (the v2 web version, ADR 0028, section 4): nothing to pin there.
        if (OperatingSystem.IsBrowser())
        {
            return new HttpClientHandler();
        }

        // The managed handler on every platform, Android included: HTTP then goes through the same TLS code as the
        // WebSocket of the link (SslStream), instead of Android's own stack, which also checks the host name against a
        // certificate that names none.
        return new SocketsHttpHandler
        {
            ConnectTimeout = ConnectTimeout,
            SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = Validate },
        };
    }

    /// <summary>Applies the check to a WebSocket (<c>ClientWebSocketOptions.RemoteCertificateValidationCallback</c>).</summary>
    /// <param name="sender">Not used.</param>
    /// <param name="certificate">The certificate of the PC.</param>
    /// <param name="chain">Not used: there is no authority.</param>
    /// <param name="errors">Not used: a self-signed certificate is always « untrusted ».</param>
    /// <returns>Whether the certificate is the one of the PC.</returns>
    public bool Validate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors) => Accepts(certificate);

    /// <summary>What the check saw, for the log: fingerprints are not secrets.</summary>
    /// <returns>A sentence.</returns>
    public string Describe() => (Seen, expected) switch
    {
        (null, _) => "no certificate was shown (plain HTTP, or TLS did not get that far)",
        (_, null) => $"certificate SHA-256 {Seen} taken at first use",
        _ when Refused => $"certificate REFUSED: the PC showed SHA-256 {Seen}, the phone was paired with {expected} (the certificate of the PC changed, or another computer answers at this address): pair again",
        _ => $"certificate SHA-256 {Seen} is the pinned one",
    };

    private bool Accepts(X509Certificate? certificate)
    {
        if (certificate is null)
        {
            return false;
        }

        Seen = FingerprintOf(certificate);
        var accepted = expected is null || string.Equals(Seen, expected, StringComparison.OrdinalIgnoreCase);
        Refused = !accepted;
        return accepted;
    }
}
