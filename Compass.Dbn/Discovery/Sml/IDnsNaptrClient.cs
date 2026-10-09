namespace Compass.Dbn.Discovery.Sml;

public interface IDnsNaptrClient
{
    /// <summary>
    /// NAPTR records for <paramref name="name"/>. A non-existent name or a name without NAPTR records returns an empty list;
    /// technical failures (timeouts, server failures) throw.
    /// </summary>
    Task<IReadOnlyList<DnsNaptrRecord>> QueryNaptrAsync(string name, CancellationToken cancellationToken);
}
