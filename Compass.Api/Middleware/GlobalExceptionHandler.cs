using System.Text.Json;
using Compass.Api.Contracts;
using Compass.Application.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;

namespace Compass.Api.Middleware;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var method = context.Request.Method;
        var endpoint = context.Request.Path.Value;

        // CorrelationId is attached to every log event from the log context.
        var (statusCode, response) = exception switch
        {
            ValidationException validation => LogValidation(validation),
            NotFoundException notFound => LogKnown(LogLevel.Information, StatusCodes.Status404NotFound, notFound.Message),
            ConflictException conflict => LogKnown(LogLevel.Warning, StatusCodes.Status409Conflict, conflict.Message),
            _ => LogUnexpected()
        };

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(response, cancellationToken);

        return true;

        (int, ApiResponse<object>) LogValidation(ValidationException validation)
        {
            // Property names only: attempted values may contain participant identifiers or other sensitive data.
            var errors = validation.Errors
                .GroupBy(e => ToCamelCasePath(e.PropertyName))
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

            logger.LogWarning("Request validation failed for {Method} {Endpoint} on {InvalidFields}",
                method, endpoint, errors.Keys);

            return (StatusCodes.Status400BadRequest, ApiResponse<object>.Fail("Request validation failed.", new { errors }));
        }

        (int, ApiResponse<object>) LogKnown(LogLevel level, int status, string message)
        {
            logger.Log(level, "Request {Method} {Endpoint} returned {StatusCode}: {Reason}", method, endpoint, status, message);
            return (status, ApiResponse<object>.Fail(message));
        }

        (int, ApiResponse<object>) LogUnexpected()
        {
            // Full details go to the application log only.
            logger.LogError(exception, "Unhandled exception while processing {Method} {Endpoint}", method, endpoint);
            return (StatusCodes.Status500InternalServerError, ApiResponse<object>.Fail("An unexpected error occurred."));
        }
    }

    // "Identifiers[0].Scheme" -> "identifiers[0].scheme", matching the camelCase JSON contract.
    private static string ToCamelCasePath(string propertyName) =>
        string.Join('.', propertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
