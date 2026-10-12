using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Documents.Validation;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// Outcome of building a Core Invoice. <see cref="Xml"/> is only ever set when every validation layer passed, so an
/// unvalidated document can never leave the builder.
/// </summary>
public sealed record DbnCoreInvoiceDocumentResult
{
    private DbnCoreInvoiceDocumentResult(string invoiceNumber, bool documentGenerated, byte[]? xml, DbnDocumentValidationResult validation)
    {
        InvoiceNumber = invoiceNumber;
        DocumentGenerated = documentGenerated;
        Xml = xml;
        Validation = validation;
    }

    public bool IsValid => Xml is not null;

    /// <summary>UTF-8 (no BOM) UBL 2.3 Invoice XML; null unless <see cref="IsValid"/>.</summary>
    public byte[]? Xml { get; }

    /// <summary>Whether XML was produced at all (false when input validation failed first).</summary>
    public bool DocumentGenerated { get; }

    public string InvoiceNumber { get; }

    /// <summary>The document type identifier to discover and send under, identical to discovery's lookup value.</summary>
    public DbnIdentifier DocumentTypeIdentifier => DbnProtocolIdentifiers.CoreInvoiceDocumentType;

    /// <summary>The process identifier, identical to the document's cbc:ProfileID.</summary>
    public DbnIdentifier ProcessIdentifier => DbnProtocolIdentifiers.NoProcessIdentifier;

    public DbnDocumentValidationResult Validation { get; }

    internal static DbnCoreInvoiceDocumentResult Valid(string invoiceNumber, byte[] xml) =>
        new(invoiceNumber, documentGenerated: true, xml, DbnDocumentValidationResult.Valid);

    internal static DbnCoreInvoiceDocumentResult Invalid(string invoiceNumber, bool documentGenerated, IReadOnlyList<DbnDocumentValidationError> errors) =>
        new(invoiceNumber, documentGenerated, xml: null, new DbnDocumentValidationResult(errors));
}
