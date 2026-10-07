using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Application.Participants.Models;
using Compass.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Compass.Application.Participants.Commands;

public sealed class AddParticipantCapabilityCommandHandler(
    IParticipantRepository participants,
    ICertificateRepository certificates,
    ILogger<AddParticipantCapabilityCommandHandler> logger)
    : IRequestHandler<AddParticipantCapabilityCommand, CreatedParticipantCapabilityDto>
{
    public async Task<CreatedParticipantCapabilityDto> Handle(AddParticipantCapabilityCommand command, CancellationToken cancellationToken)
    {
        var participant = await participants.GetByIdAsync(command.ParticipantId, cancellationToken)
            ?? throw new NotFoundException("Participant was not found.");

        if (!participant.IsActive)
        {
            throw new ConflictException("Participant is inactive.");
        }

        if (command.CertificateId is { } certificateId
            && !await certificates.ExistsAsync(certificateId, cancellationToken))
        {
            throw new NotFoundException("Certificate was not found.");
        }

        var documentType = command.DocumentType!;
        var processId = command.ProcessId!;
        var transportProfile = command.TransportProfile!;

        // Checked up front for a clean 409; the unique capability index remains the final guard.
        if (await participants.CapabilityExistsAsync(participant.Id, documentType, processId, transportProfile, cancellationToken))
        {
            throw new ConflictException("The participant capability already exists.");
        }

        var capability = new ParticipantCapability
        {
            Id = Guid.NewGuid(),
            ParticipantId = participant.Id,
            DocumentType = documentType,
            ProcessId = processId,
            TransportProfile = transportProfile,
            EndpointUrl = command.EndpointUrl!,
            CertificateId = command.CertificateId,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        participants.AddCapability(capability);
        await participants.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Capability {CapabilityId} added to participant {ParticipantId} for document type {DocumentType} and process {ProcessId}",
            capability.Id, capability.ParticipantId, capability.DocumentType, capability.ProcessId);

        return new CreatedParticipantCapabilityDto(
            capability.Id,
            capability.ParticipantId,
            capability.DocumentType,
            capability.ProcessId,
            capability.TransportProfile,
            capability.EndpointUrl,
            capability.CertificateId,
            capability.IsActive,
            capability.CreatedAt);
    }
}
