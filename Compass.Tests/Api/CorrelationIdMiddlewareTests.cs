using Compass.Api.Middleware;
using Microsoft.AspNetCore.Http;

namespace Compass.Tests.Api;

public class CorrelationIdMiddlewareTests
{
    // The endpoint echoes HttpContext.TraceIdentifier so tests can confirm it matches the header.
    private static Task<ApiTestHost> StartAsync() =>
        ApiTestHost.StartAsync(context => context.Response.WriteAsync(context.TraceIdentifier));

    private static async Task<(string Header, string TraceIdentifier)> SendAsync(ApiTestHost host, string? correlationId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        if (correlationId is not null) request.Headers.Add(CorrelationIdMiddleware.HeaderName, correlationId);

        var response = await host.Client.SendAsync(request);

        return (Assert.Single(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName)),
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ValidIncomingGuid_IsPreserved()
    {
        await using var host = await StartAsync();
        var incoming = Guid.NewGuid().ToString();

        var (header, traceIdentifier) = await SendAsync(host, incoming);

        Assert.Equal(incoming, header);
        Assert.Equal(incoming, traceIdentifier);
    }

    [Fact]
    public async Task MissingHeader_GeneratesGuid()
    {
        await using var host = await StartAsync();

        var (header, traceIdentifier) = await SendAsync(host, null);

        Assert.True(Guid.TryParse(header, out _));
        Assert.Equal(header, traceIdentifier);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task InvalidHeader_GeneratesNewGuid(string incoming)
    {
        await using var host = await StartAsync();

        var (header, traceIdentifier) = await SendAsync(host, incoming);

        Assert.NotEqual(incoming, header);
        Assert.True(Guid.TryParse(header, out var generated) && generated != Guid.Empty);
        Assert.Equal(header, traceIdentifier);
    }
}
