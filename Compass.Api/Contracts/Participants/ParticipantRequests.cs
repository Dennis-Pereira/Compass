using Compass.Domain.Enums;

namespace Compass.Api.Contracts.Participants;

// Properties are nullable so missing values reach FluentValidation instead of failing model binding.
public sealed record CreateParticipantRequest(
    Guid ClientApplicationId,
    string? Name,
    CompassEnvironment? Environment,
    List<CreateParticipantIdentifierRequest?>? Identifiers);

public sealed record CreateParticipantIdentifierRequest(string? Scheme, string? Value, bool IsPrimary);

public sealed record AddParticipantCapabilityRequest(
    string? DocumentType,
    string? ProcessId,
    string? TransportProfile,
    string? EndpointUrl,
    Guid? CertificateId);
