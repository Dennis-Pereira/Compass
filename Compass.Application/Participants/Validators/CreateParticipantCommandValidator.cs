using Compass.Application.Participants.Commands;
using Compass.Application.Participants.Models;
using FluentValidation;

namespace Compass.Application.Participants.Validators;

public sealed class CreateParticipantCommandValidator : AbstractValidator<CreateParticipantCommand>
{
    public CreateParticipantCommandValidator()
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
    private static bool HasDuplicates(IEnumerable<CreateParticipantIdentifierDto> identifiers) =>
        identifiers
            .Select(i => (Scheme: i.Scheme?.ToUpperInvariant(), Value: i.Value?.ToUpperInvariant()))
            .GroupBy(i => i)
            .Any(g => g.Count() > 1);
}
