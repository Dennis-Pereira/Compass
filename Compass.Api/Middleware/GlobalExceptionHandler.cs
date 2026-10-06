using Compass.Api.Contracts;
using Microsoft.AspNetCore.Diagnostics;

namespace Compass.Api.Middleware;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        // Full details go to the application log only (CorrelationId is attached from the log context).
        logger.LogError(exception, "Unhandled exception while processing {Method} {Endpoint}",
            context.Request.Method, context.Request.Path.Value);

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(
            ApiResponse<object>.Fail("An unexpected error occurred."), cancellationToken);

        return true;
    }
}
