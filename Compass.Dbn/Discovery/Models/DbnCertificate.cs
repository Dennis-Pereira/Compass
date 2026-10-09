namespace Compass.Dbn.Discovery.Models;

/// <summary>A decoded public X.509 certificate (DER) with non-secret metadata. Never contains a private key.</summary>
public sealed record DbnCertificate(
    byte[] Der,
    string Sha256Thumbprint,
    string Subject,
    string Issuer,
    string SerialNumber,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter);
