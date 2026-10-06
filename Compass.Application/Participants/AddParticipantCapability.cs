using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Compass.Application.Participants;

public sealed record AddParticipantCapabilityCommand(
    Guid ParticipantId,
    string? DocumentType,
    string? ProcessId,
    string? TransportProfile,
    string? EndpointUrl,
    Guid? CertificateId) : IRequest<CreatedParticipantCapabilityResult>
{
    public string? DocumentType { get; } = DocumentType?.Trim();
    public string? ProcessId { get; } = ProcessId?.Trim();
    public string? TransportProfile { get; } = TransportProfile?.Trim();
    public string? EndpointUrl { get; } = EndpointUrl?.Trim();
}

public sealed record CreatedParticipantCapabilityResult(
    Guid Id,
    Guid ParticipantId,
    string DocumentType,
    string ProcessId,
    string TransportProfile,
    string EndpointUrl,
    Guid? CertificateId,
    bool IsActive,
    DateTimeOffset CreatedAt);

public sealed class AddParticipantCapabilityValidator : AbstractValidator<AddParticipantCapabilityCommand>
{
    public AddParticipantCapabilityValidator()
    {
        RuleFor(x => x.ParticipantId).NotEmpty();
        RuleFor(x => x.DocumentType).NotEmpty().MaximumLength(300);
        RuleFor(x => x.ProcessId).NotEmpty().MaximumLength(300);
        RuleFor(x => x.TransportProfile).NotEmpty().MaximumLength(200);
        RuleFor(x => x.EndpointUrl)
            .NotEmpty()
            .MaximumLength(2000)
            .Must(BeAbsoluteUri).WithMessage("'Endpoint Url' must be a valid absolute URI.");
    }

    // Excludes local file paths, which some platforms parse as absolute file:// URIs.
    private static bool BeAbsoluteUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.IsFile;
}

public sealed class AddParticipantCapabilityHandler(
    IParticipantRepository participants,
    ICertificateRepository certificates,
    ILogger<AddParticipantCapabilityHandler> logger)
    : IRequestHandler<AddParticipantCapabilityCommand, CreatedParticipantCapabilityResult>
{
    public async Task<CreatedParticipantCapabilityResult> Handle(AddParticipantCapabilityCommand command, CancellationToken cancellationToken)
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

        return new CreatedParticipantCapabilityResult(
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
