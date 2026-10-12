namespace Compass.Dbn.Documents.CoreInvoice.Models;

/// <summary>Business data of a party. Its network identifier comes from Compass, not from invoiceData.</summary>
public sealed record DbnCoreInvoiceParty(
    string Name,
    DbnCoreInvoiceAddress Address,
    DbnCoreInvoiceLegalEntity? LegalEntity,
    DbnCoreInvoiceContact? Contact);
