using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery;

public interface IDbnParticipantDiscoveryService
{
    /// <summary>
    /// SML → SMP ServiceGroup → ServiceMetadata → DBN AS4 endpoint and certificates. Read-only; changes no Compass data.
    /// Throws <see cref="DbnDiscoveryException"/> with a classified <see cref="DbnDiscoveryFailureKind"/> on failure.
    /// </summary>
    Task<DbnDiscoveryResult> DiscoverAsync(DbnDiscoveryRequest request, CancellationToken cancellationToken);
}
