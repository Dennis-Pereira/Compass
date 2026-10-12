namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>Builds and validates DBNAlliance Core Invoice (UBL 2.3) documents.</summary>
public interface IDbnCoreInvoiceService
{
    /// <summary>
    /// Builds the Core Invoice and validates it in three layers (input, UBL 2.3 XSD, DBN profile). Fails closed: the
    /// result carries XML only when all layers pass. Never throws for invalid input; validation failures are returned.
    /// </summary>
    Task<DbnCoreInvoiceDocumentResult> BuildAsync(DbnCoreInvoiceBuildRequest request, CancellationToken cancellationToken);
}
