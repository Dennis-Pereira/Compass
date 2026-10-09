using Compass.Dbn.Discovery.Models;
using Compass.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Compass.Dbn.Discovery.Sml;

/// <summary>SML Profile v1.2 §4: DNS name construction, NAPTR lookup and DBN SMP record selection.</summary>
public sealed class DbnSmlResolver(IDnsNaptrClient dnsClient, ILogger<DbnSmlResolver> logger) : IDbnSmlResolver
{
    public async Task<Uri> ResolveSmpUriAsync(DbnIdentifier participantIdentifier, CompassEnvironment environment, CancellationToken cancellationToken)
    {
        var dnsName = DbnSmlNameBuilder.BuildDnsName(participantIdentifier, environment);

        // The DNS name is a hash; the participant identifier value itself is never logged.
        logger.LogInformation("SML lookup started in {Environment} for participant scheme {ParticipantScheme} using {DnsName}",
            environment, participantIdentifier.Scheme, dnsName);

        IReadOnlyList<DnsNaptrRecord> records;
        try
        {
            records = await dnsClient.QueryNaptrAsync(dnsName, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.DnsTechnicalFailure, "The DBN SML could not be queried.", exception);
        }

        // Service values are case insensitive; records for other services are not ours to interpret.
        var candidates = records
            .Where(r => string.Equals(r.Service?.Trim(), DbnProtocolIdentifiers.SmpNaptrService, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Order)
            .ThenBy(r => r.Preference)
            .ToList();

        if (candidates.Count == 0)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.ParticipantNotRegistered, "The participant is not registered in the DBN SML.");
        }

        // The profile allows only one record per service; two equally preferred records cannot be resolved deterministically.
        if (candidates.Count > 1 && candidates[0].Order == candidates[1].Order && candidates[0].Preference == candidates[1].Preference)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmlResponse, "The DBN SML returned ambiguous SMP records.");
        }

        var smpUri = ParseRecord(candidates[0]);

        logger.LogInformation("SML resolved SMP {SmpUri}", smpUri);
        return smpUri;
    }

    private static Uri ParseRecord(DnsNaptrRecord record)
    {
        if (!string.Equals(record.Flags?.Trim(), "U", StringComparison.OrdinalIgnoreCase))
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmlResponse, "The DBN SML returned an SMP record with unsupported flags.");
        }

        // Format "!{regular expression}!{URL}!". The profile says clients SHOULD ignore the expression and use the URL.
        var expression = record.RegularExpression ?? string.Empty;
        var parts = expression.Length >= 3 && expression[0] == '!' ? expression.Split('!') : [];
        if (parts.Length != 4 || parts[0].Length != 0 || parts[3].Length != 0 || parts[2].Length == 0)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmlResponse, "The DBN SML returned a malformed SMP record.");
        }

        return DbnUriValidator.TryCreateSmpBaseUri(parts[2], out var uri)
            ? uri
            : throw new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmlResponse, "The DBN SML returned an invalid SMP URL.");
    }
}
