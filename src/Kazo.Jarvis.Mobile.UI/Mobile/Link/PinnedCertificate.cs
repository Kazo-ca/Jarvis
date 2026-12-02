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
    private readonly string? expected;

    /// <summary>Creates the check.</summary>
    /// <param name="expected">
    /// The fingerprint received in the code QR; <see langword="null"/> when the pairing was typed, in which case the
    /// first certificate seen is taken and kept (<see cref="Seen"/>).
    /// </param>
    public PinnedCertificate(string? expected) => this.expected = expected;

    /// <summary>The fingerprint of the last certificate the PC showed, in hexadecimal.</summary>
    public string? Seen { get; private set; }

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

        return new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, certificate, _, _) => Accepts(certificate) };
    }

    /// <summary>Applies the check to a WebSocket (<c>ClientWebSocketOptions.RemoteCertificateValidationCallback</c>).</summary>
    /// <param name="sender">Not used.</param>
    /// <param name="certificate">The certificate of the PC.</param>
    /// <param name="chain">Not used: there is no authority.</param>
    /// <param name="errors">Not used: a self-signed certificate is always « untrusted ».</param>
    /// <returns>Whether the certificate is the one of the PC.</returns>
    public bool Validate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors) => Accepts(certificate);

    private bool Accepts(X509Certificate? certificate)
    {
        if (certificate is null)
        {
            return false;
        }

        Seen = FingerprintOf(certificate);
        return expected is null || string.Equals(Seen, expected, StringComparison.OrdinalIgnoreCase);
    }
}
