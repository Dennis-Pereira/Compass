using DnsClient;
using DnsClient.Protocol;
using Microsoft.Extensions.Options;

namespace Compass.Dbn.Discovery.Sml;

/// <summary>NAPTR lookups through the system DNS servers using DnsClient.NET. No caching (discovery caching is out of scope).</summary>
public sealed class DnsNaptrClient : IDnsNaptrClient
{
    private readonly LookupClient _lookupClient;

    public DnsNaptrClient(IOptions<DbnDiscoveryOptions> options)
    {
        _lookupClient = new LookupClient(new LookupClientOptions
        {
            UseCache = false,
            Timeout = TimeSpan.FromSeconds(options.Value.DnsTimeoutSeconds),
            Retries = 2,
            UseTcpFallback = true,
            ThrowDnsErrors = false
        });
    }

    public async Task<IReadOnlyList<DnsNaptrRecord>> QueryNaptrAsync(string name, CancellationToken cancellationToken)
    {
        var response = await _lookupClient.QueryAsync(name, QueryType.NAPTR, QueryClass.IN, cancellationToken);

        if (response.Header.ResponseCode == DnsHeaderResponseCode.NotExistentDomain)
        {
            return [];
        }

        if (response.HasError)
        {
            throw new InvalidOperationException($"DNS NAPTR query failed with response code {response.Header.ResponseCode}.");
        }

        return response.Answers.OfType<NAPtrRecord>()
            .Select(r => new DnsNaptrRecord(r.Order, r.Preference, r.Flags, r.Services, r.RegularExpression, r.Replacement.Value))
            .ToList();
    }
}
