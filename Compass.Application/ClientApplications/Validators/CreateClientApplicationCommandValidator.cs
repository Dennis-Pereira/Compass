using Compass.Application.ClientApplications.Commands;
using FluentValidation;

namespace Compass.Application.ClientApplications.Validators;

public sealed class CreateClientApplicationCommandValidator : AbstractValidator<CreateClientApplicationCommand>
{
    public CreateClientApplicationCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(100);
    }
}
