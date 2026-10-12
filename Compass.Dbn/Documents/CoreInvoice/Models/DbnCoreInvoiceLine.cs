namespace Compass.Dbn.Documents.CoreInvoice.Models;

public sealed record DbnCoreInvoiceLine(
    string Id,
    string? Note,
    decimal Quantity,
    string? UnitCode,
    decimal LineExtensionAmount,
    string? OrderLineId,
    IReadOnlyList<DbnCoreInvoiceAllowanceCharge> AllowanceCharges,
    DbnCoreInvoiceItem Item,
    decimal PriceAmount,
    decimal? BaseQuantity);
