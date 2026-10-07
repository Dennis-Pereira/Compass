using Compass.Application.Participants.Commands;
using FluentValidation;

namespace Compass.Application.Participants.Validators;

public sealed class AddParticipantCapabilityCommandValidator : AbstractValidator<AddParticipantCapabilityCommand>
{
    public AddParticipantCapabilityCommandValidator()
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
