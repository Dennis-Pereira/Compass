using Compass.Api.Contracts;
using Compass.Api.Contracts.ClientApplications;
using Compass.Application.ClientApplications.Commands;
using Compass.Application.ClientApplications.Models;
using Compass.Application.ClientApplications.Queries;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Compass.Api.Controllers;

[ApiController]
[Route("api/v1/client-applications")]
public sealed class ClientApplicationsController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateClientApplicationRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CreateClientApplicationCommand(request.Name, request.Code), cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = result.Id },
            ApiResponse<CreatedClientApplicationDto>.Ok(result, "Client application created successfully."));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetClientApplicationQuery(id), cancellationToken);

        return Ok(ApiResponse<ClientApplicationDto>.Ok(result, "Client application retrieved successfully."));
    }
}
