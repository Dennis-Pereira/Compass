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
}
