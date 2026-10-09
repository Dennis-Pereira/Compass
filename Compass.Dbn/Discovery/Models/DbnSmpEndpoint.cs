namespace Compass.Dbn.Discovery.Models;

/// <summary>An SMP Endpoint as published, before selection and validation.</summary>
public sealed record DbnSmpEndpoint(
    string TransportProfile,
    string AddressUri,
    DateTimeOffset? ActivationDate,
    DateTimeOffset? ExpirationDate,
    IReadOnlyList<DbnSmpCertificate> Certificates);
