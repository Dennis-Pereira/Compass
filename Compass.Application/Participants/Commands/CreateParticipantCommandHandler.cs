using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Application.Participants.Models;
using Compass.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Compass.Application.Participants.Commands;

public sealed class CreateParticipantCommandHandler(
    IClientApplicationRepository clientApplications,
    IParticipantRepository participants,
    ILogger<CreateParticipantCommandHandler> logger)
    : IRequestHandler<CreateParticipantCommand, CreatedParticipantDto>
{
    public async Task<CreatedParticipantDto> Handle(CreateParticipantCommand command, CancellationToken cancellationToken)
    {
        var clientApplication = await clientApplications.GetByIdAsync(command.ClientApplicationId, cancellationToken)
            ?? throw new NotFoundException("Client application was not found.");

        if (!clientApplication.IsActive)
        {
            throw new ConflictException("Client application is inactive.");
        }

        var identifiers = command.Identifiers!
            .Select(i => (Scheme: i.Scheme!, Value: i.Value!, i.IsPrimary))
            .ToList();

        // Checked up front for a clean 409; the unique Scheme + Value index remains the final guard.
        foreach (var (scheme, value, _) in identifiers)
        {
            if (await participants.IdentifierExistsAsync(scheme, value, cancellationToken))
            {
                throw new ConflictException("One or more participant identifiers are already registered.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var participant = new Participant
        {
            Id = Guid.NewGuid(),
            ClientApplicationId = clientApplication.Id,
            Name = command.Name!,
            Environment = command.Environment!.Value,
            IsActive = true,
            CreatedAt = now,
            Identifiers = identifiers
                .Select(i => new ParticipantIdentifier
                {
                    Id = Guid.NewGuid(),
                    Scheme = i.Scheme,
                    Value = i.Value,
                    IsPrimary = i.IsPrimary,
                    CreatedAt = now
                })
                .ToList()
        };

        // Participant and identifiers are saved in one SaveChanges call, which EF Core wraps in a transaction.
        participants.Add(participant);
        await participants.SaveChangesAsync(cancellationToken);

        // Identifier values are intentionally not logged.
        logger.LogInformation(
            "Participant {ParticipantId} created for client application {ClientApplicationId} in {Environment} with {IdentifierCount} identifier(s)",
            participant.Id, participant.ClientApplicationId, participant.Environment, participant.Identifiers.Count);

        return new CreatedParticipantDto(
            participant.Id,
            participant.ClientApplicationId,
            participant.Name,
            participant.Environment,
            participant.IsActive,
            participant.Identifiers.Select(i => new CreatedParticipantIdentifierDto(i.Id, i.Scheme, i.Value, i.IsPrimary)).ToList(),
            participant.CreatedAt);
    }
}
