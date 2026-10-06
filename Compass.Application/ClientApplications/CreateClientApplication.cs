using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Compass.Application.ClientApplications;

public sealed record CreateClientApplicationCommand(string? Name, string? Code) : IRequest<CreatedClientApplicationResult>
{
    public string? Name { get; } = Name?.Trim();
    public string? Code { get; } = Code?.Trim();
}

public sealed record CreatedClientApplicationResult(Guid Id, string Name, string Code, bool IsActive, DateTimeOffset CreatedAt);

public sealed class CreateClientApplicationValidator : AbstractValidator<CreateClientApplicationCommand>
{
    public CreateClientApplicationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(100);
    }
}

public sealed class CreateClientApplicationHandler(
    IClientApplicationRepository clientApplications,
    ILogger<CreateClientApplicationHandler> logger)
    : IRequestHandler<CreateClientApplicationCommand, CreatedClientApplicationResult>
{
    public async Task<CreatedClientApplicationResult> Handle(CreateClientApplicationCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code!;

        // Checked up front for a clean 409; the unique index on Code remains the final guard.
        if (await clientApplications.ExistsByCodeAsync(code, cancellationToken))
        {
            throw new ConflictException("A client application with the same code already exists.");
        }

        var clientApplication = new ClientApplication
        {
            Id = Guid.NewGuid(),
            Name = command.Name!,
            Code = code,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        clientApplications.Add(clientApplication);
        await clientApplications.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Client application {ClientApplicationId} created with code {Code}",
            clientApplication.Id, clientApplication.Code);

        return new CreatedClientApplicationResult(
            clientApplication.Id, clientApplication.Name, clientApplication.Code, clientApplication.IsActive, clientApplication.CreatedAt);
    }
}
