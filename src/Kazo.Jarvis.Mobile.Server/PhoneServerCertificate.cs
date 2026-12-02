using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Kazo.Jarvis.Kernel.Secrets;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The certificate of the phone server (ADR 0028, section 3): made by Jarvis on first use, kept in the vault with its
/// private key, and pinned by the phones through the fingerprint the code QR carries. No authority signs it: the
/// phone trusts this certificate and no other, whatever the address.
/// </summary>
public static partial class PhoneServerCertificate
{
    /// <summary>Where the vault keeps the certificate and its key (PKCS #12, base 64).</summary>
    public static SecretRef Secret { get; } = new("Mobile.ServerCertificate");

    /// <summary>Reads the certificate from the vault, or makes and keeps a new one.</summary>
    /// <param name="vault">The vault.</param>
    /// <param name="logger">Says whether the certificate was read, made or replaced; never its key.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The certificate, with its private key.</returns>
    public static async Task<X509Certificate2> LoadOrCreateAsync(ISecretVault vault, ILogger? logger = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vault);
        if (await vault.GetAsync(Secret, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            try
            {
                var read = X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(kept.Reveal()), null, X509KeyStorageFlags.Exportable);
                if (logger is not null)
                {
                    LogRead(logger, FingerprintOf(read), read.NotAfter);
                }

                return read;
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException)
            {
                // A damaged certificate is replaced: the phones must be paired again, as with a new PC.
                if (logger is not null)
                {
                    LogDamaged(logger, exception);
                }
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
        var created = X509CertificateLoader.LoadPkcs12(exported, null, X509KeyStorageFlags.Exportable);
        if (logger is not null)
        {
            LogMade(logger, FingerprintOf(created));
        }

        return created;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The certificate of the phone server was read from the vault (SHA-256 {Fingerprint}, valid until {Until:yyyy-MM-dd}).")]
    private static partial void LogRead(ILogger logger, string fingerprint, DateTime until);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The certificate of the phone server kept in the vault is unreadable: a new one replaces it, and every phone must be paired again.")]
    private static partial void LogDamaged(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "A new certificate was made for the phone server (SHA-256 {Fingerprint}).")]
    private static partial void LogMade(ILogger logger, string fingerprint);

    /// <summary>The fingerprint the phones pin: the SHA-256 of the certificate, in hexadecimal.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The fingerprint.</returns>
    public static string FingerprintOf(X509Certificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));
    }
}
