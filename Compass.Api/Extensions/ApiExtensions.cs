using System.Text.Json.Serialization;
using Compass.Api.Contracts;
using Compass.Api.Middleware;
using Microsoft.AspNetCore.Mvc;

namespace Compass.Api.Extensions;

public static class ApiExtensions
{
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<HttpTrafficLoggingOptions>(configuration.GetSection(HttpTrafficLoggingOptions.SectionName));
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddControllers()
            .AddJsonOptions(options =>
            {
                // Hide System.Text.Json exception details (type names, byte positions) from validation messages.
                options.AllowInputFormatterExceptionMessages = false;
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            })
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = context =>
                {
                    var errors = context.ModelState
                        .Where(entry => entry.Value is { Errors.Count: > 0 })
                        .ToDictionary(
                            entry => entry.Key,
                            entry => entry.Value!.Errors
                                .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? "The value is invalid." : error.ErrorMessage)
                                .ToArray());

                    return new BadRequestObjectResult(ApiResponse<object>.Fail("Request validation failed.", new { errors }));
                });

        return services;
    }

    /// <summary>
    /// Order matters: the correlation ID wraps everything, traffic logging wraps the exception handler
    /// so it also records the standardized 500 response.
    /// </summary>
    public static IApplicationBuilder UseApiMiddleware(this IApplicationBuilder app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<RequestResponseLoggingMiddleware>();

        // The empty fallback pipeline is required in .NET 8 when only IExceptionHandler is registered.
        app.UseExceptionHandler(_ => { });

        return app;
    }
}
