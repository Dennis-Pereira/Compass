using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using MediatR;

namespace Compass.Application.Participants;

public sealed record GetParticipantQuery(Guid Id) : IRequest<ParticipantResult>;

public sealed record ParticipantResult(
    Guid Id,
    Guid ClientApplicationId,
    string Name,
    CompassEnvironment Environment,
    bool IsActive,
    IReadOnlyList<ParticipantIdentifierResult> Identifiers,
    IReadOnlyList<ParticipantCapabilityResult> Capabilities,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static ParticipantResult From(Participant entity) => new(
        entity.Id,
        entity.ClientApplicationId,
        entity.Name,
        entity.Environment,
        entity.IsActive,
        entity.Identifiers.Select(ParticipantIdentifierResult.From).ToList(),
        entity.Capabilities.Select(ParticipantCapabilityResult.From).ToList(),
        entity.CreatedAt,
        entity.UpdatedAt);
}

public sealed record ParticipantIdentifierResult(Guid Id, string Scheme, string Value, bool IsPrimary, DateTimeOffset CreatedAt)
{
    public static ParticipantIdentifierResult From(ParticipantIdentifier entity) =>
        new(entity.Id, entity.Scheme, entity.Value, entity.IsPrimary, entity.CreatedAt);
}

public sealed record ParticipantCapabilityResult(
    Guid Id,
    string DocumentType,
    string ProcessId,
    string TransportProfile,
    string EndpointUrl,
    Guid? CertificateId,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static ParticipantCapabilityResult From(ParticipantCapability entity) => new(
        entity.Id,
        entity.DocumentType,
        entity.ProcessId,
        entity.TransportProfile,
        entity.EndpointUrl,
        entity.CertificateId,
        entity.IsActive,
        entity.CreatedAt,
        entity.UpdatedAt);
}

public sealed class GetParticipantHandler(IParticipantRepository participants)
    : IRequestHandler<GetParticipantQuery, ParticipantResult>
{
    public async Task<ParticipantResult> Handle(GetParticipantQuery query, CancellationToken cancellationToken)
    {
        var participant = await participants.GetByIdWithDetailsAsync(query.Id, cancellationToken)
            ?? throw new NotFoundException("Participant was not found.");

        return ParticipantResult.From(participant);
    }
}
