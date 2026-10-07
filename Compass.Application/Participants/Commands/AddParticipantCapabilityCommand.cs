using Compass.Application.Participants.Models;
using MediatR;

namespace Compass.Application.Participants.Commands;

public sealed record AddParticipantCapabilityCommand(
    Guid ParticipantId,
    string? DocumentType,
    string? ProcessId,
    string? TransportProfile,
    string? EndpointUrl,
    Guid? CertificateId) : IRequest<CreatedParticipantCapabilityDto>
{
    public string? DocumentType { get; } = DocumentType?.Trim();
    public string? ProcessId { get; } = ProcessId?.Trim();
    public string? TransportProfile { get; } = TransportProfile?.Trim();
    public string? EndpointUrl { get; } = EndpointUrl?.Trim();
}
