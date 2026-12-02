using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Kazo.Jarvis.Kernel.Secrets;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The certificate of the phone server (ADR 0028, section 3): made by Jarvis on first use, kept in the vault with its
/// private key, and pinned by the phones through the fingerprint the code QR carries. No authority signs it: the
/// phone trusts this certificate and no other, whatever the address.
/// </summary>
public static class PhoneServerCertificate
{
    /// <summary>Where the vault keeps the certificate and its key (PKCS #12, base 64).</summary>
    public static SecretRef Secret { get; } = new("Mobile.ServerCertificate");

    /// <summary>Reads the certificate from the vault, or makes and keeps a new one.</summary>
    /// <param name="vault">The vault.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The certificate, with its private key.</returns>
    public static async Task<X509Certificate2> LoadOrCreateAsync(ISecretVault vault, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vault);
        if (await vault.GetAsync(Secret, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            try
            {
                return X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(kept.Reveal()), null, X509KeyStorageFlags.Exportable);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException)
            {
                // A damaged certificate is replaced: the phones must be paired again, as with a new PC.
            }
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Kazo.Jarvis phone server", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var now = DateTimeOffset.UtcNow;
        using var made = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(20));
        var exported = made.Export(X509ContentType.Pkcs12);
        await vault.SetAsync(Secret, new SecretValue(Convert.ToBase64String(exported)), cancellationToken).ConfigureAwait(false);
        return X509CertificateLoader.LoadPkcs12(exported, null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>The fingerprint the phones pin: the SHA-256 of the certificate, in hexadecimal.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The fingerprint.</returns>
    public static string FingerprintOf(X509Certificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));
    }
}
