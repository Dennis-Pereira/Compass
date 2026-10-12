namespace Compass.Dbn.Documents.CoreInvoice.Models;

public sealed record DbnCoreInvoiceItem(
    string Name,
    string? Description,
    string? BuyersItemId,
    string? SellersItemId,
    string? Gtin);
