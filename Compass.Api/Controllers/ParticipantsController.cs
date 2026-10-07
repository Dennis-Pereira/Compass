using Compass.Api.Contracts;
using Compass.Api.Contracts.Participants;
using Compass.Application.Participants.Commands;
using Compass.Application.Participants.Models;
using Compass.Application.Participants.Queries;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Compass.Api.Controllers;

[ApiController]
[Route("api/v1/participants")]
public sealed class ParticipantsController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateParticipantRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateParticipantCommand(
            request.ClientApplicationId,
            request.Name,
            request.Environment,
            request.Identifiers?
                .Select(i => new CreateParticipantIdentifierDto(i?.Scheme, i?.Value, i?.IsPrimary ?? false))
                .ToList());

        var result = await sender.Send(command, cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = result.Id },
            ApiResponse<CreatedParticipantDto>.Ok(result, "Participant created successfully."));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetParticipantQuery(id), cancellationToken);

        return Ok(ApiResponse<ParticipantDto>.Ok(result, "Participant retrieved successfully."));
    }

    [HttpPost("{participantId}/capabilities")]
    public async Task<IActionResult> AddCapability(
        Guid participantId,
        AddParticipantCapabilityRequest request,
        CancellationToken cancellationToken)
    {
        var command = new AddParticipantCapabilityCommand(
            participantId,
            request.DocumentType,
            request.ProcessId,
            request.TransportProfile,
            request.EndpointUrl,
            request.CertificateId);

        var result = await sender.Send(command, cancellationToken);

        // No single-capability GET endpoint exists, so there is no Location to point to.
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<CreatedParticipantCapabilityDto>.Ok(result, "Participant capability added successfully."));
    }
}
