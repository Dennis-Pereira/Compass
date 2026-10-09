using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery.Smp;

/// <summary>Read-only OASIS SMP 2.0 client (GET only). Throws <see cref="DbnDiscoveryException"/> on failure.</summary>
public interface IDbnSmpClient
{
    Task<DbnServiceGroup> GetServiceGroupAsync(Uri smpBaseUri, DbnIdentifier participantIdentifier, CancellationToken cancellationToken);

    /// <summary>Fetches, parses and signature-verifies one ServiceMetadata resource. Redirect elements are returned, not followed.</summary>
    Task<DbnServiceMetadata> GetServiceMetadataAsync(
        Uri smpBaseUri,
        DbnIdentifier participantIdentifier,
        DbnIdentifier documentTypeIdentifier,
        CancellationToken cancellationToken);
}
