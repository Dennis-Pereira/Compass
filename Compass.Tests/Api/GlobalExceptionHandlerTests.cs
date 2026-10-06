using System.Net;
using System.Text.Json;
using Compass.Api.Middleware;
using Compass.Application.Exceptions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging;

namespace Compass.Tests.Api;

public class GlobalExceptionHandlerTests
{
    private const string InternalDetail = "Server=sql01;Password=hunter2";

    private static Task<ApiTestHost> StartThrowingAsync() =>
        ApiTestHost.StartAsync(_ => throw new InvalidOperationException(InternalDetail));

    [Fact]
    public async Task UnhandledException_ReturnsStandard500Envelope_WithoutDetails()
    {
        await using var host = await StartThrowingAsync();

        var response = await host.Client.GetAsync("/fails");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(CorrelationIdMiddleware.HeaderName, response.Headers.Select(h => h.Key));
        Assert.DoesNotContain(InternalDetail, body);
        Assert.DoesNotContain(nameof(InvalidOperationException), body);

        var envelope = JsonDocument.Parse(body).RootElement;
        Assert.False(envelope.GetProperty("success").GetBoolean());
        Assert.Equal("An unexpected error occurred.", envelope.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, envelope.GetProperty("exception").ValueKind);
        Assert.Equal(JsonValueKind.Null, envelope.GetProperty("data").ValueKind);
    }

    [Fact]
    public async Task UnhandledException_IsLogged_AndTrafficEventRecordsThe500()
    {
        await using var host = await StartThrowingAsync();

        await host.Client.GetAsync("/fails");

        var error = Assert.Single(host.Logs, e => e.Category == typeof(GlobalExceptionHandler).FullName);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Equal(InternalDetail, error.Exception?.Message);

        var traffic = Assert.Single(host.TrafficEvents);
        Assert.Equal(500, traffic.Properties["StatusCode"]);
        var responseBody = Assert.IsType<Dictionary<string, object?>>(traffic.Properties["@ResponseBody"]);
        Assert.Equal(false, responseBody["success"]);
    }

    [Fact]
    public async Task ValidationException_Returns400_WithGroupedCamelCaseErrors()
    {
        await using var host = await ApiTestHost.StartAsync(_ => throw new ValidationException(
        [
            new ValidationFailure("Identifiers[0].Scheme", "First message."),
            new ValidationFailure("Identifiers[0].Scheme", "Second message."),
            new ValidationFailure("Name", "Name message.")
        ]));

        var (status, envelope) = await GetAsync(host);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertFailure(envelope, "Request validation failed.");
        var errors = envelope.GetProperty("data").GetProperty("errors");
        Assert.Equal(["First message.", "Second message."], errors.GetProperty("identifiers[0].scheme").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["Name message."], errors.GetProperty("name").EnumerateArray().Select(e => e.GetString()));

        var log = Assert.Single(host.Logs, e => e.Category == typeof(GlobalExceptionHandler).FullName);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Null(log.Exception);
    }

    [Theory]
    [InlineData(typeof(NotFoundException), HttpStatusCode.NotFound, LogLevel.Information)]
    [InlineData(typeof(ConflictException), HttpStatusCode.Conflict, LogLevel.Warning)]
    public async Task KnownException_ReturnsMappedStatus_WithItsSafeMessage(Type exceptionType, HttpStatusCode expectedStatus, LogLevel expectedLevel)
    {
        await using var host = await ApiTestHost.StartAsync(_ => throw (Exception)Activator.CreateInstance(exceptionType, "Safe public message.")!);

        var (status, envelope) = await GetAsync(host);

        Assert.Equal(expectedStatus, status);
        AssertFailure(envelope, "Safe public message.");
        Assert.Equal(JsonValueKind.Null, envelope.GetProperty("data").ValueKind);

        var log = Assert.Single(host.Logs, e => e.Category == typeof(GlobalExceptionHandler).FullName);
        Assert.Equal(expectedLevel, log.Level);
        Assert.Null(log.Exception);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Envelope)> GetAsync(ApiTestHost host)
    {
        var response = await host.Client.GetAsync("/fails");
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    private static void AssertFailure(JsonElement envelope, string message)
    {
        Assert.False(envelope.GetProperty("success").GetBoolean());
        Assert.Equal(message, envelope.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, envelope.GetProperty("exception").ValueKind);
    }
}