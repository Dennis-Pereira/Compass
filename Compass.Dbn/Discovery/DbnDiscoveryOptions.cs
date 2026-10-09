namespace Compass.Dbn.Discovery;

/// <summary>Operational discovery settings (not protocol identifiers).</summary>
public sealed class DbnDiscoveryOptions
{
    public const string SectionName = "DbnDiscovery";

    public int SmpTimeoutSeconds { get; set; } = 15;

    /// <summary>SMP responses larger than this are rejected without being parsed.</summary>
    public int MaxSmpResponseBytes { get; set; } = 1048576;

    public int DnsTimeoutSeconds { get; set; } = 5;
}
