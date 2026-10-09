using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery;

/// <summary>Chooses the DBN AS4 endpoint and its usable certificates from one ProcessMetadata group (SMP Profile v1.0 §5.3).</summary>
internal static class DbnEndpointSelector
{
    private const string Signing = "bdxr-as4-signing";
    private const string Encryption = "bdxr-as4-encryption";
    private const string SigningEncryption = "bdxr-as4-signing-encryption";

    public static DbnSelectedEndpoint Select(DbnProcessMetadata group, DateTimeOffset now)
    {
        // Only the DBN AS4 transport is usable; AS2, Peppol AS4 or other profiles are ignored.
        var active = group.Endpoints
            .Where(e => DbnIdentifierComparer.TextEquals(e.TransportProfile, DbnProtocolIdentifiers.As4TransportProfile))
            .Where(e => (e.ActivationDate is null || e.ActivationDate <= now) && (e.ExpirationDate is null || e.ExpirationDate > now))
            .ToList();

        if (active.Count == 0)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.EndpointNotFound, "The receiver has no active DBN AS4 endpoint for this process.");
        }

        // The profile allows only one activated, unexpired endpoint per transport profile; never pick one arbitrarily.
        if (active.Count > 1)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmpResponse, "The SMP publishes more than one active DBN AS4 endpoint.");
        }

        var endpoint = active[0];

        // SMP clients MUST ignore endpoints without a valid certificate.
        var certificates = ValidCertificates(endpoint, now);
        if (certificates.Count == 0)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.CertificateInvalid, "The DBN AS4 endpoint has no currently valid certificate.");
        }

        // DBN AS4 Profile §4.2.6: encryption is mandatory, so an encryption-capable certificate is required (BDXR AS4 §2.2.36).
        // The receipt is signed with the SMP-published signing certificate (BDXR AS4 §2.2.5, §2.2.22), so one is required too.
        // A single signing-encryption certificate may fill both roles; separate certificates are equally valid.
        var encryption = SingleForRole(certificates, "encryption", Encryption, SigningEncryption);
        var signing = SingleForRole(certificates, "signing", Signing, SigningEncryption);

        if (!DbnUriValidator.TryCreateAs4Endpoint(endpoint.AddressUri, out var address))
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmpResponse, "The DBN AS4 endpoint address is not a valid HTTP(S) URL.");
        }

        return new DbnSelectedEndpoint(endpoint, address, certificates, encryption, signing);
    }

    private static DbnEndpointCertificate SingleForRole(IReadOnlyList<DbnEndpointCertificate> certificates, string role, params string[] typeCodes)
    {
        var candidates = certificates.Where(c => typeCodes.Contains(c.TypeCode, StringComparer.OrdinalIgnoreCase)).ToList();

        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new DbnDiscoveryException(DbnDiscoveryFailureKind.CertificateInvalid,
                $"The DBN AS4 endpoint has no currently valid {role} certificate."),
            _ => throw new DbnDiscoveryException(DbnDiscoveryFailureKind.CertificateInvalid,
                $"The DBN AS4 endpoint publishes more than one valid {role} certificate.")
        };
    }

    private static IReadOnlyList<DbnEndpointCertificate> ValidCertificates(DbnSmpEndpoint endpoint, DateTimeOffset now)
    {
        var valid = new List<DbnEndpointCertificate>();

        foreach (var published in endpoint.Certificates)
        {
            // TypeCodes come from BDXR AS4 §2.3; unknown codes are not interpreted. Both SMP dates are required (1..1),
            // activation is inclusive and expiration exclusive.
            if (!DbnProtocolIdentifiers.As4CertificateTypeCodes.Contains(published.TypeCode)
                || !string.Equals(published.MimeCode, DbnProtocolIdentifiers.CertificateMimeCode, StringComparison.OrdinalIgnoreCase)
                || published.ActivationDate is not { } activation || published.ExpirationDate is not { } expiration
                || activation > now || expiration <= now)
            {
                continue;
            }

            var certificate = DbnCertificateReader.TryReadBase64Der(published.ContentBase64);
            if (certificate is null || certificate.NotBefore > now || certificate.NotAfter <= now)
            {
                continue;
            }

            valid.Add(new DbnEndpointCertificate(published.TypeCode, certificate, activation, expiration));
        }

        // Same-TypeCode periods must not overlap, so two valid ones cannot be told apart safely.
        if (valid.GroupBy(c => c.TypeCode, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.CertificateInvalid, "The DBN AS4 endpoint publishes ambiguous certificates.");
        }

        return valid;
    }
}

internal sealed record DbnSelectedEndpoint(
    DbnSmpEndpoint Endpoint,
    Uri Address,
    IReadOnlyList<DbnEndpointCertificate> Certificates,
    DbnEndpointCertificate EncryptionCertificate,
    DbnEndpointCertificate SigningCertificate);
