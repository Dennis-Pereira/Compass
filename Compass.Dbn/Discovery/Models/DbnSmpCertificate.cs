namespace Compass.Dbn.Discovery.Models;

/// <summary>An endpoint Certificate element as published, before decoding and validation.</summary>
public sealed record DbnSmpCertificate(
    string TypeCode,
    string? MimeCode,
    string ContentBase64,
    DateTimeOffset? ActivationDate,
    DateTimeOffset? ExpirationDate);
