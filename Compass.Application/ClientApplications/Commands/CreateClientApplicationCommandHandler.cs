using Compass.Application.Abstractions.Persistence;
using Compass.Application.ClientApplications.Models;
using Compass.Application.Exceptions;
using Compass.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Compass.Application.ClientApplications.Commands;

public sealed class CreateClientApplicationCommandHandler(
    IClientApplicationRepository clientApplications,
    ILogger<CreateClientApplicationCommandHandler> logger)
    : IRequestHandler<CreateClientApplicationCommand, CreatedClientApplicationDto>
{
    public async Task<CreatedClientApplicationDto> Handle(CreateClientApplicationCommand command, CancellationToken cancellationToken)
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

        return new CreatedClientApplicationDto(
            clientApplication.Id, clientApplication.Name, clientApplication.Code, clientApplication.IsActive, clientApplication.CreatedAt);
    }
}
