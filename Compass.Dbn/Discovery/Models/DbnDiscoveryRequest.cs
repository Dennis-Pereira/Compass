using Compass.Domain.Enums;

namespace Compass.Dbn.Discovery.Models;

/// <summary>What to discover. The caller chooses the document type and process; discovery is not tied to Core Invoice.</summary>
public sealed record DbnDiscoveryRequest(
    CompassEnvironment Environment,
    DbnIdentifier ParticipantIdentifier,
    DbnIdentifier DocumentTypeIdentifier,
    DbnIdentifier ProcessIdentifier);
