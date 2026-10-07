using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Compass.Api.Middleware;
using Compass.Application;
using Compass.Application.Abstractions.Persistence;
using Compass.Tests.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Compass.Tests.Api;

/// <summary>Invoice and message endpoints through the real middleware, controllers and MediatR pipeline over fakes.</summary>
public class InvoiceControllerTests
{
    private readonly FakeClientApplicationRepository _clientApplications = new();
    private readonly FakeParticipantRepository _participants = new();
    private readonly FakeInvoiceRepository _invoices = new();
    private readonly FakeMessageRepository _messages = new();

    private Task<ApiTestHost> StartAsync() =>
        ApiTestHost.StartAsync(endpoint: null, configureServices: services => services
            .AddApplication()
            .AddSingleton<IClientApplicationRepository>(_clientApplications)
            .AddSingleton<IParticipantRepository>(_participants)
            .AddSingleton<IInvoiceRepository>(_invoices)
            .AddSingleton<IMessageRepository>(_messages)
            .AddSingleton<IAuditEventRepository>(new FakeAuditEventRepository())
            .AddSingleton<IUnitOfWork>(new FakeUnitOfWork()));

    private static async Task<JsonElement> ReadEnvelopeAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<HttpResponseMessage> PostInvoiceAsync(ApiTestHost host)
    {
        var client = _clientApplications.Seed();
        var sender = _participants.Seed(client.Id);

        return await host.Client.PostAsJsonAsync("/api/invoices", new
        {
            clientApplicationId = client.Id,
            externalInvoiceId = "ERP-INV-10001",
            senderParticipantId = sender.Id,
            receiverIdentifier = new { scheme = "US:EIN", value = "123456789" },
            invoiceNumber = "INV-10001",
            currency = "USD",
            totalAmount = 1250.50m,
            invoiceData = new { lines = new[] { new { description = "Widget" } } }
        });
    }

    [Fact]
    public async Task PostInvoice_Returns202_WithEnvelopeLocationAndCorrelationId()
    {
        await using var host = await StartAsync();

        var response = await PostInvoiceAsync(host);
        var envelope = await ReadEnvelopeAsync(response);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(envelope.GetProperty("success").GetBoolean());
        Assert.Equal("Invoice accepted for processing.", envelope.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, envelope.GetProperty("exception").ValueKind);

        var data = envelope.GetProperty("data");
        Assert.Equal(["invoiceId", "messageId", "externalInvoiceId", "status", "correlationId", "acceptedAt"],
            data.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Queued", data.GetProperty("status").GetString());

        var invoiceId = data.GetProperty("invoiceId").GetGuid();
        Assert.EndsWith($"/api/invoices/{invoiceId}", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);

        var correlationHeader = Assert.Single(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName));
        Assert.Equal(Guid.Parse(correlationHeader), data.GetProperty("correlationId").GetGuid());
    }

    [Fact]
    public async Task PostInvoice_InvalidRequest_Returns400()
    {
        await using var host = await StartAsync();

        var response = await host.Client.PostAsJsonAsync("/api/invoices", new { currency = "US", totalAmount = 0, invoiceData = new[] { 1 } });
        var errors = (await ReadEnvelopeAsync(response)).GetProperty("data").GetProperty("errors");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        foreach (var field in new[] { "clientApplicationId", "externalInvoiceId", "receiverIdentifier.scheme", "currency", "totalAmount", "invoiceData" })
        {
            Assert.True(errors.TryGetProperty(field, out _), $"missing error for {field}");
        }
    }

    [Fact]
    public async Task PostInvoice_InvalidReceiverIdentifier_ReportsNestedContractPaths()
    {
        await using var host = await StartAsync();

        var response = await host.Client.PostAsJsonAsync("/api/invoices", new
        {
            receiverIdentifier = new { scheme = " ", value = new string('v', 251) }
        });
        var errors = (await ReadEnvelopeAsync(response)).GetProperty("data").GetProperty("errors");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("'Receiver Identifier Scheme' must not be empty.", Assert.Single(errors.GetProperty("receiverIdentifier.scheme").EnumerateArray()).GetString());
        Assert.StartsWith("The length of 'Receiver Identifier Value' must be 250 characters or fewer.",
            Assert.Single(errors.GetProperty("receiverIdentifier.value").EnumerateArray()).GetString());
        Assert.False(errors.TryGetProperty("receiverIdentifierScheme", out _));
        Assert.False(errors.TryGetProperty("receiverIdentifierValue", out _));
    }

    [Fact]
    public async Task GetInvoiceAndMessage_AfterIntake_Return200WithStringEnums()
    {
        await using var host = await StartAsync();
        var accepted = (await ReadEnvelopeAsync(await PostInvoiceAsync(host))).GetProperty("data");

        var invoice = await host.Client.GetAsync($"/api/invoices/{accepted.GetProperty("invoiceId").GetGuid()}");
        var invoiceEnvelope = await ReadEnvelopeAsync(invoice);
        Assert.Equal(HttpStatusCode.OK, invoice.StatusCode);
        Assert.Equal("Invoice retrieved successfully.", invoiceEnvelope.GetProperty("message").GetString());
        var invoiceData = invoiceEnvelope.GetProperty("data");
        Assert.Equal(("Queued", "Outbound"), (invoiceData.GetProperty("status").GetString(), invoiceData.GetProperty("direction").GetString()));
        Assert.False(invoiceData.TryGetProperty("requestPayloadJson", out _));
        Assert.False(invoiceData.TryGetProperty("invoiceData", out _));

        var message = await host.Client.GetAsync($"/api/messages/{accepted.GetProperty("messageId").GetGuid()}");
        var messageEnvelope = await ReadEnvelopeAsync(message);
        Assert.Equal(HttpStatusCode.OK, message.StatusCode);
        Assert.Equal("Message retrieved successfully.", messageEnvelope.GetProperty("message").GetString());
        var messageData = messageEnvelope.GetProperty("data");
        Assert.Equal(("Queued", "Outbound", "Test"),
            (messageData.GetProperty("status").GetString(), messageData.GetProperty("direction").GetString(), messageData.GetProperty("environment").GetString()));
        Assert.Equal(accepted.GetProperty("correlationId").GetGuid(), messageData.GetProperty("correlationId").GetGuid());
        Assert.False(messageData.TryGetProperty("senderParticipantIdentifier", out _));
        Assert.False(messageData.TryGetProperty("receiverParticipantIdentifier", out _));
    }

    [Theory]
    [InlineData("/api/invoices/{0}", "Invoice was not found.")]
    [InlineData("/api/messages/{0}", "Message was not found.")]
    public async Task Get_Missing_Returns404Envelope(string route, string expectedMessage)
    {
        await using var host = await StartAsync();

        var response = await host.Client.GetAsync(string.Format(route, Guid.NewGuid()));
        var envelope = await ReadEnvelopeAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(envelope.GetProperty("success").GetBoolean());
        Assert.Equal(expectedMessage, envelope.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, envelope.GetProperty("data").ValueKind);
    }
}
