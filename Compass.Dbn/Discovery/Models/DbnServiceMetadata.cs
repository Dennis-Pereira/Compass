namespace Compass.Dbn.Discovery.Models;

/// <summary>Parsed, signature-verified SMP ServiceMetadata.</summary>
public sealed record DbnServiceMetadata(
    DbnIdentifier ParticipantIdentifier,
    DbnIdentifier DocumentTypeIdentifier,
    IReadOnlyList<DbnProcessMetadata> ProcessMetadata,
    DbnCertificate SigningCertificate);
