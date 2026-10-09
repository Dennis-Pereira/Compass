using Compass.Dbn.Discovery.Models;
using Compass.Domain.Enums;

namespace Compass.Dbn.Discovery.Sml;

public interface IDbnSmlResolver
{
    /// <summary>Resolves the participant's SMP base URI from the DBN SML. Throws <see cref="DbnDiscoveryException"/> on failure.</summary>
    Task<Uri> ResolveSmpUriAsync(DbnIdentifier participantIdentifier, CompassEnvironment environment, CancellationToken cancellationToken);
}
