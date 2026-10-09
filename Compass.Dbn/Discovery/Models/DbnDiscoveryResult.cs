namespace Compass.Dbn.Discovery.Models;

/// <summary>
/// Resolved receiver metadata. Contains no raw XML, HTTP headers or DNS packets.
/// <para>
/// A result is only returned when the endpoint has the certificates DBN AS4 requires: a signing-capable certificate
/// (receipt signature, BDXR AS4 §2.2.5) and an encryption-capable certificate (DBN AS4 Profile §4.2.6 makes encryption
/// mandatory; BDXR AS4 §2.2.36).
/// </para>
/// <para>
/// IMPORTANT: a result does not mean the metadata is trusted. An AS4 send MUST NOT use this metadata unless
/// <see cref="SmpSignerChainTrusted"/> is true (DBN SMP Profile v1.0 §7).
/// </para>
/// </summary>
public sealed record DbnDiscoveryResult(
    DbnIdentifier ParticipantIdentifier,
    Uri SmpUri,
    Uri? RedirectedSmpUri,
    DbnIdentifier DocumentTypeIdentifier,
    DbnIdentifier ProcessIdentifier,
    string TransportProfile,
    Uri As4Endpoint,
    IReadOnlyList<DbnEndpointCertificate> EndpointCertificates,
    DbnEndpointCertificate EncryptionCertificate,
    DbnEndpointCertificate SigningCertificate,
    DbnCertificate SmpSigningCertificate)
{
    /// <summary>The ServiceMetadata signature verified (canonicalization, digest, signature value, signer validity period).</summary>
    public bool SmpSignatureCryptographicallyValid { get; init; }

    /// <summary>
    /// Whether the SMP signer chains to the DBNAlliance CA under the DBNAlliance Certificate Policy. Always false until the
    /// DBNAlliance TEST/PRODUCTION trust anchors are supplied through onboarding; it is never inferred from the OS root store
    /// or from the embedded certificate.
    /// </summary>
    public bool SmpSignerChainTrusted { get; init; }
}
