namespace Compass.Dbn.Documents.CoreInvoice.Models;

/// <summary>The document TaxTotal with its single TaxSubtotal (Core Invoice Profile v1.1: TaxSubtotal 1..1).</summary>
public sealed record DbnCoreInvoiceTax(
    decimal TaxAmount,
    decimal? TaxableAmount,
    string CategoryId,
    string? CategorySchemeId,
    decimal? Percent,
    string? ExemptionReason);
