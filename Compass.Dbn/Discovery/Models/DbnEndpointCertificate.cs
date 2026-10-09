namespace Compass.Dbn.Discovery.Models;

/// <summary>A currently valid certificate of the selected AS4 endpoint, with its BDXR AS4 TypeCode and SMP usage period.</summary>
public sealed record DbnEndpointCertificate(
    string TypeCode,
    DbnCertificate Certificate,
    DateTimeOffset ActivationDate,
    DateTimeOffset ExpirationDate);
