namespace Compass.Dbn.Documents.CoreInvoice.Models;

public sealed record DbnCoreInvoiceAddress(
    IReadOnlyList<string> Lines,
    string? CityName,
    string? PostalZone,
    string? CountrySubentityCode,
    string CountryCode);
