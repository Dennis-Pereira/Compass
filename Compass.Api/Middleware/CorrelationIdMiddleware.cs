using Serilog.Context;

namespace Compass.Api.Middleware;

public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Guid.TryParse(context.Request.Headers[HeaderName], out var incoming) && incoming != Guid.Empty
            ? incoming.ToString()
            : Guid.NewGuid().ToString();

        context.TraceIdentifier = correlationId;

        // Set on start rather than now: the exception handler clears response headers before writing its 500 response.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }
}
