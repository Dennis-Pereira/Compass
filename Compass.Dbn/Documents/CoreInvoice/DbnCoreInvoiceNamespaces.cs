using System.Xml.Linq;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>The only namespaces a generated Core Invoice uses (OASIS UBL 2.3).</summary>
internal static class DbnCoreInvoiceNamespaces
{
    public static readonly XNamespace Invoice = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    public static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    public static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
}
