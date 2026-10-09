namespace Compass.Dbn.Discovery.Sml;

/// <summary>A NAPTR resource record as returned by DNS.</summary>
public sealed record DnsNaptrRecord(int Order, int Preference, string Flags, string Service, string RegularExpression, string Replacement);
