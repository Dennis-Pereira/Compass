namespace Compass.Dbn.Documents.CoreInvoice.Models;

/// <summary>The Core Invoice content parsed from invoiceData. Authoritative Compass values (invoice number, currency,
/// total, participant identifiers) are deliberately not part of it; see DbnCoreInvoiceBuildRequest.</summary>
public sealed record DbnCoreInvoiceData(
    DateOnly IssueDate,
    DateOnly? DueDate,
    string? Note,
    string? BuyerReference,
    DbnCoreInvoiceOrderReference? OrderReference,
    DbnCoreInvoiceParty Supplier,
    DbnCoreInvoiceParty Customer,
    DbnCoreInvoiceDelivery? Delivery,
    IReadOnlyList<DbnCoreInvoicePaymentMeans> PaymentMeans,
    IReadOnlyList<string> PaymentTerms,
    IReadOnlyList<DbnCoreInvoiceAllowanceCharge> AllowanceCharges,
    DbnCoreInvoiceTax? Tax,
    IReadOnlyList<DbnCoreInvoiceLine> Lines);
