namespace Compass.Dbn.Discovery.Models;

/// <summary>Parsed SMP ServiceGroup: the participant and the document types (service references) it supports.</summary>
public sealed record DbnServiceGroup(DbnIdentifier ParticipantIdentifier, IReadOnlyList<DbnIdentifier> ServiceReferences);
