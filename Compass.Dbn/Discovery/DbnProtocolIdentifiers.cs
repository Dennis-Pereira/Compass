using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery;

/// <summary>Normative DBNAlliance / OASIS identifiers. Protocol constants, deliberately not configurable.</summary>
internal static class DbnProtocolIdentifiers
{
    /// <summary>SML Profile v1.2 §4.1.</summary>
    public const string TestSmlZone = "sml.dbnalliance.com";
    public const string ProductionSmlZone = "sml.dbnalliance.net";

    /// <summary>NAPTR service field (SML Profile v1.2 §4.3, SMP Profile v1.0 §8).</summary>
    public const string SmpNaptrService = "oasis-bdxr-smp-2#dbnalliance-1.1";

    /// <summary>Endpoint TransportProfileID (DBN AS4 Profile v1.0 §5).</summary>
    public const string As4TransportProfile = "bdxr-as4-1.0#dbnalliance-1.0";

    /// <summary>SMPVersionID (SMP Profile v1.0 §5.2/§5.3).</summary>
    public const string SmpVersion = "2.0";

    /// <summary>Certificate/ContentBinaryObject/@mimeCode (SMP Profile v1.0 §5.3).</summary>
    public const string CertificateMimeCode = "application/base64";

    /// <summary>Certificate/TypeCode values (OASIS BDXR AS4 v1.0 §2.3).</summary>
    public static readonly IReadOnlySet<string> As4CertificateTypeCodes =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bdxr-as4-signing", "bdxr-as4-encryption", "bdxr-as4-signing-encryption" };

    public const string ServiceGroupNamespace = "http://docs.oasis-open.org/bdxr/ns/SMP/2/ServiceGroup";
    public const string ServiceMetadataNamespace = "http://docs.oasis-open.org/bdxr/ns/SMP/2/ServiceMetadata";
    public const string BasicComponentsNamespace = "http://docs.oasis-open.org/bdxr/ns/SMP/2/BasicComponents";
    public const string AggregateComponentsNamespace = "http://docs.oasis-open.org/bdxr/ns/SMP/2/AggregateComponents";

    /// <summary>Required ServiceMetadata signature canonicalization (OASIS SMP 2.0 §5.6.2.1).</summary>
    public const string Canonicalization11 = "http://www.w3.org/2006/12/xml-c14n11";

    /// <summary>Business document type identifier scheme for XML documents (Policy for Using Identifiers v1.2.1 §5.2.1).</summary>
    public const string DocumentTypeScheme = "bdx-docid-qns";

    /// <summary>
    /// Core Invoice CustomizationID and document type identifier (Core Invoice Profile v1.1 §4.2; Policy for Using
    /// Identifiers v1.2.1 Appendix B).
    /// </summary>
    public const string CoreInvoiceCustomizationId =
        "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##DBNAlliance-1.0-data-Core";

    /// <summary>
    /// "No predefined business process" (Core Invoice Profile v1.1 §4.2 ProfileID; Appendix B lists it for every DBN
    /// document type). Processes carry no scheme (Policy for Using Identifiers v1.2.1 §5.4).
    /// </summary>
    public const string NoProcess = "bdx:noprocess";

    /// <summary>UBLVersionID (Core Invoice Profile v1.1 §4.2: MUST always be "2.3").</summary>
    public const string UblVersion = "2.3";

    /// <summary>The Core Invoice document type, exactly as discovery looks it up in the receiver's SMP.</summary>
    public static DbnIdentifier CoreInvoiceDocumentType { get; } = new(DocumentTypeScheme, CoreInvoiceCustomizationId);

    /// <summary>The process every Core Invoice is currently sent under.</summary>
    public static DbnIdentifier NoProcessIdentifier { get; } = new(null, NoProcess);
}
