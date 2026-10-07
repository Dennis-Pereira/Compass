using Compass.Api.Contracts;
using Compass.Application.Messages.Models;
using Compass.Application.Messages.Queries;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Compass.Api.Controllers;

[ApiController]
[Route("api/messages")]
public sealed class MessagesController(ISender sender) : ControllerBase
{
    [HttpGet("{messageId}")]
    public async Task<IActionResult> Get(Guid messageId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetMessageQuery(messageId), cancellationToken);

        return Ok(ApiResponse<MessageDto>.Ok(result, "Message retrieved successfully."));
    }
}
