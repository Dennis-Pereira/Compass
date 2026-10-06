using System.Net;
using System.Text;
using Compass.Api.Middleware;
using Microsoft.AspNetCore.Http;

namespace Compass.Tests.Api;

public class RequestResponseLoggingMiddlewareTests
{
    // Reads the request body downstream (as model binding would) and echoes it back unchanged.
    private static Task<ApiTestHost> StartEchoAsync(int maxBodySizeBytes = 1048576) =>
        ApiTestHost.StartAsync(async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var body = await reader.ReadToEndAsync();

            context.Response.ContentType = context.Request.ContentType;
            await context.Response.WriteAsync(body);
        }, maxBodySizeBytes);

    private static async Task<(string ClientBody, LogEntry Traffic)> PostAsync(ApiTestHost host, string body, string mediaType = "application/json")
    {
        var response = await host.Client.PostAsync("/echo", new StringContent(body, Encoding.UTF8, mediaType));
        return (await response.Content.ReadAsStringAsync(), Assert.Single(host.TrafficEvents));
    }

    private static Dictionary<string, object?> AsObject(object? value) => Assert.IsType<Dictionary<string, object?>>(value);

    private sealed class UnknownLengthContent : HttpContent
    {
        private readonly byte[] _data;

        public UnknownLengthContent(string json)
        {
            _data = Encoding.UTF8.GetBytes(json);
            Headers.ContentType = new("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(_data).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    [Fact]
    public async Task JsonBodies_AreCaptured_AndStreamsArePreserved()
    {
        await using var host = await StartEchoAsync();
        const string json = """{"name":"Compass","amount":12.5,"lines":[1,2]}""";

        var (clientBody, traffic) = await PostAsync(host, json);

        Assert.Equal(json, clientBody);
        Assert.Equal("POST", traffic.Properties["Method"]);
        Assert.Equal("/echo", traffic.Properties["Endpoint"]);
        Assert.Equal(200, traffic.Properties["StatusCode"]);
        Assert.IsType<double>(traffic.Properties["ElapsedMilliseconds"]);

        foreach (var key in new[] { "@RequestBody", "@ResponseBody" })
        {
            var body = AsObject(traffic.Properties[key]);
            Assert.Equal("Compass", body["name"]);
            Assert.Equal(12.5m, body["amount"]);
            Assert.Equal([1L, 2L], Assert.IsType<List<object?>>(body["lines"]));
        }
    }

    [Fact]
    public async Task SensitiveProperties_AreRedacted_AtAnyDepth()
    {
        await using var host = await StartEchoAsync();
        const string json = """{"user":"u1","Password":"p","settings":{"apiKey":"k","tokens":[{"refresh_token":"r"}]}}""";

        var (clientBody, traffic) = await PostAsync(host, json);

        Assert.Equal(json, clientBody);
        var body = AsObject(traffic.Properties["@RequestBody"]);
        Assert.Equal("u1", body["user"]);
        Assert.Equal(RequestResponseLoggingMiddleware.Redacted, body["Password"]);

        var settings = AsObject(body["settings"]);
        Assert.Equal(RequestResponseLoggingMiddleware.Redacted, settings["apiKey"]);

        var token = AsObject(Assert.Single(Assert.IsType<List<object?>>(settings["tokens"])));
        Assert.Equal(RequestResponseLoggingMiddleware.Redacted, token["refresh_token"]);
    }

    [Fact]
    public async Task OversizedBodies_AreNotCaptured_ButStillDelivered()
    {
        await using var host = await StartEchoAsync(maxBodySizeBytes: 16);
        const string json = """{"description":"longer than sixteen bytes"}""";

        var (clientBody, traffic) = await PostAsync(host, json);

        Assert.Equal(json, clientBody);
        Assert.Equal(RequestResponseLoggingMiddleware.OversizedBody, traffic.Properties["@RequestBody"]);
        Assert.Equal(RequestResponseLoggingMiddleware.OversizedBody, traffic.Properties["@ResponseBody"]);
    }

    [Fact]
    public async Task OversizedChunkedRequest_IsNotCaptured_ButIsDeliveredInFull()
    {
        await using var host = await StartEchoAsync(maxBodySizeBytes: 1024);
        var json = $$"""{"description":"{{new string('x', 64 * 1024)}}"}""";

        // No Content-Length, so the middleware must stop reading at the limit rather than short-circuit on the header.
        var request = new HttpRequestMessage(HttpMethod.Post, "/echo") { Content = new UnknownLengthContent(json) };
        request.Headers.TransferEncodingChunked = true;

        var response = await host.Client.SendAsync(request);

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(json, await response.Content.ReadAsStringAsync());
        Assert.Equal(RequestResponseLoggingMiddleware.OversizedBody, Assert.Single(host.TrafficEvents).Properties["@RequestBody"]);
    }

    [Fact]
    public async Task NonJsonBodies_AreNotLogged()
    {
        await using var host = await StartEchoAsync();

        var (clientBody, traffic) = await PostAsync(host, "password=secret", "text/plain");

        Assert.Equal("password=secret", clientBody);
        Assert.Equal(RequestResponseLoggingMiddleware.NonJsonBody, traffic.Properties["@RequestBody"]);
        Assert.Equal(RequestResponseLoggingMiddleware.NonJsonBody, traffic.Properties["@ResponseBody"]);
    }

    [Fact]
    public async Task InvalidJsonBodies_AreNotLogged()
    {
        await using var host = await StartEchoAsync();

        var (_, traffic) = await PostAsync(host, """{"password":"secret" """);

        Assert.Equal(RequestResponseLoggingMiddleware.InvalidJsonBody, traffic.Properties["@RequestBody"]);
        Assert.Equal(RequestResponseLoggingMiddleware.InvalidJsonBody, traffic.Properties["@ResponseBody"]);
    }

    [Fact]
    public async Task EmptyBodies_AreLoggedAsNull()
    {
        await using var host = await ApiTestHost.StartAsync(context =>
        {
            context.Response.StatusCode = StatusCodes.Status202Accepted;
            return Task.CompletedTask;
        });

        await host.Client.GetAsync("/empty");

        var traffic = Assert.Single(host.TrafficEvents);
        Assert.Equal(202, traffic.Properties["StatusCode"]);
        Assert.Null(traffic.Properties["@RequestBody"]);
        Assert.Null(traffic.Properties["@ResponseBody"]);
    }
}
