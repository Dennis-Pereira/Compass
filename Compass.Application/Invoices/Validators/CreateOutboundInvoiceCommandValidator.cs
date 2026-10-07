using System.Text.Json;
using Compass.Application.Invoices.Commands;
using FluentValidation;

namespace Compass.Application.Invoices.Validators;

public sealed class CreateOutboundInvoiceCommandValidator : AbstractValidator<CreateOutboundInvoiceCommand>
{
    public CreateOutboundInvoiceCommandValidator()
    {
        RuleFor(x => x.ClientApplicationId).NotEmpty();
        RuleFor(x => x.ExternalInvoiceId).NotEmpty().MaximumLength(200);
        RuleFor(x => x.SenderParticipantId).NotEmpty();
        // The command is flattened, but errors are reported against the nested HTTP contract path.
        RuleFor(x => x.ReceiverIdentifierScheme).NotEmpty().MaximumLength(100)
            .OverridePropertyName("ReceiverIdentifier.Scheme").WithName("Receiver Identifier Scheme");
        RuleFor(x => x.ReceiverIdentifierValue).NotEmpty().MaximumLength(250)
            .OverridePropertyName("ReceiverIdentifier.Value").WithName("Receiver Identifier Value");
        RuleFor(x => x.InvoiceNumber).NotEmpty().MaximumLength(200);
        // Stop after NotEmpty so a blank currency reports one error, not also a length error.
        RuleFor(x => x.Currency).Cascade(CascadeMode.Stop).NotEmpty().Length(3);

        // decimal(18,2) column: reject values SQL Server would otherwise round or overflow.
        RuleFor(x => x.TotalAmount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);

        // Deeper invoice content is validated by later document processing, not at intake.
        RuleFor(x => x.InvoiceData)
            .Must(data => data.ValueKind == JsonValueKind.Object)
            .WithMessage("'Invoice Data' must be a JSON object.");

        RuleFor(x => x.CorrelationId).NotEmpty();
    }
}
