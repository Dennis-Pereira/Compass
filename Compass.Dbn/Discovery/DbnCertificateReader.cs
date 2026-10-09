using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery;

internal static class DbnCertificateReader
{
    /// <summary>Decodes a Base64 DER X.509 public certificate; null for anything else (bad Base64, PKCS#12, PEM, PKCS#7, keys).</summary>
    public static DbnCertificate? TryReadBase64Der(string base64)
    {
        var bytes = new byte[base64.Length];
        if (!Convert.TryFromBase64String(base64, bytes, out var length) || length == 0)
        {
            return null;
        }

        var der = bytes[..length];
        try
        {
            if (X509Certificate2.GetCertContentType(der) != X509ContentType.Cert)
            {
                return null;
            }

            using var certificate = new X509Certificate2(der);
            return certificate.HasPrivateKey ? null : FromCertificate(certificate);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public static DbnCertificate FromCertificate(X509Certificate2 certificate) => new(
        certificate.RawData,
        certificate.GetCertHashString(HashAlgorithmName.SHA256),
        certificate.Subject,
        certificate.Issuer,
        certificate.SerialNumber,
        new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero),
        new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero));
}
