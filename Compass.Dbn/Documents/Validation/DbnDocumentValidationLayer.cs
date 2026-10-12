namespace Compass.Dbn.Documents.Validation;

public enum DbnDocumentValidationLayer
{
    /// <summary>The input data (invoiceData and authoritative Compass values) before any XML is produced.</summary>
    Input,

    /// <summary>The generated XML against the official OASIS UBL 2.3 XSD.</summary>
    UblSchema,

    /// <summary>The XML against the DBNAlliance profile rules (published Schematron assertions and normative profile rules).</summary>
    DbnProfile
}
