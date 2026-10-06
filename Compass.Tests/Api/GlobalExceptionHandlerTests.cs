using System.Net;
using System.Text.Json;
using Compass.Api.Middleware;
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
}
