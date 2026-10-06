using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Compass.Application.Participants;

public sealed record CreateParticipantCommand(
    Guid ClientApplicationId,
    string? Name,
    CompassEnvironment? Environment,
    IReadOnlyList<CreateParticipantIdentifier>? Identifiers) : IRequest<CreatedParticipantResult>
{
    public string? Name { get; } = Name?.Trim();
}

public sealed record CreateParticipantIdentifier(string? Scheme, string? Value, bool IsPrimary)
{
    public string? Scheme { get; } = Scheme?.Trim();
    public string? Value { get; } = Value?.Trim();
}

public sealed record CreatedParticipantResult(
    Guid Id,
    Guid ClientApplicationId,
    string Name,
    CompassEnvironment Environment,
    bool IsActive,
    IReadOnlyList<CreatedParticipantIdentifierResult> Identifiers,
    DateTimeOffset CreatedAt);

public sealed record CreatedParticipantIdentifierResult(Guid Id, string Scheme, string Value, bool IsPrimary);

public sealed class CreateParticipantValidator : AbstractValidator<CreateParticipantCommand>
{
    public CreateParticipantValidator()
    {
        RuleFor(x => x.ClientApplicationId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Environment).NotNull().IsInEnum();

        RuleFor(x => x.Identifiers).NotEmpty().WithMessage("At least one identifier is required.");

        RuleFor(x => x.Identifiers)
            .Must(identifiers => identifiers!.Count(i => i.IsPrimary) == 1)
            .WithMessage("Exactly one identifier must be primary.")
            .Must(identifiers => !HasDuplicates(identifiers!))
            .WithMessage("Duplicate identifiers (same scheme and value) are not allowed.")
            .When(x => x.Identifiers is { Count: > 0 });

        RuleForEach(x => x.Identifiers).ChildRules(identifier =>
        {
            identifier.RuleFor(i => i.Scheme).NotEmpty().MaximumLength(100);
            identifier.RuleFor(i => i.Value).NotEmpty().MaximumLength(250);
        });
    }

    // Case-insensitive to match SQL Server's default collation on the unique Scheme + Value index.
    private static bool HasDuplicates(IEnumerable<CreateParticipantIdentifier> identifiers) =>
        identifiers
            .Select(i => (Scheme: i.Scheme?.ToUpperInvariant(), Value: i.Value?.ToUpperInvariant()))
            .GroupBy(i => i)
            .Any(g => g.Count() > 1);
}

public sealed class CreateParticipantHandler(
    IClientApplicationRepository clientApplications,
    IParticipantRepository participants,
    ILogger<CreateParticipantHandler> logger)
    : IRequestHandler<CreateParticipantCommand, CreatedParticipantResult>
{
    public async Task<CreatedParticipantResult> Handle(CreateParticipantCommand command, CancellationToken cancellationToken)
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

        return new CreatedParticipantResult(
            participant.Id,
            participant.ClientApplicationId,
            participant.Name,
            participant.Environment,
            participant.IsActive,
            participant.Identifiers.Select(i => new CreatedParticipantIdentifierResult(i.Id, i.Scheme, i.Value, i.IsPrimary)).ToList(),
            participant.CreatedAt);
    }
}
