using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Compass.Application;
using Compass.Application.Abstractions.Persistence;
using Compass.Tests.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Compass.Tests.Api;

/// <summary>Real controllers, MediatR pipeline and validators over in-memory repositories.</summary>
public class ControllerTests
{
    private readonly FakeClientApplicationRepository _clientApplications = new();
    private readonly FakeParticipantRepository _participants = new();

    private Task<ApiTestHost> StartAsync() =>
        ApiTestHost.StartAsync(endpoint: null, configureServices: services => services
            .AddApplication()
            .AddSingleton<IClientApplicationRepository>(_clientApplications)
            .AddSingleton<IParticipantRepository>(_participants)
            .AddSingleton<ICertificateRepository>(new FakeCertificateRepository()));

    private static async Task<JsonElement> ReadEnvelopeAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    // Exact JSON property names guard the agreed API contracts against extra or missing fields.
    private static string[] PropertyNames(JsonElement element) => element.EnumerateObject().Select(p => p.Name).ToArray();

    [Fact]
    public async Task CreateClientApplication_Returns201_WithLocationAndEnvelope()
    {
        await using var host = await StartAsync();

        var response = await host.Client.PostAsJsonAsync("/api/client-applications", new { name = "Invoice Platform", code = "INVOICE_PLATFORM" });
        var envelope = await ReadEnvelopeAsync(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(envelope.GetProperty("success").GetBoolean());
        Assert.Equal("Client application created successfully.", envelope.GetProperty("message").GetString());
        var data = envelope.GetProperty("data");
        Assert.Equal(["id", "name", "code", "isActive", "createdAt"], PropertyNames(data));
        var id = data.GetProperty("id").GetGuid();
        Assert.EndsWith($"/api/client-applications/{id}", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateAndGetParticipant_UsesStringEnums()
    {
        await using var host = await StartAsync();
        var clientApplication = _clientApplications.Seed();

        var created = await host.Client.PostAsJsonAsync("/api/participants", new
        {
            clientApplicationId = clientApplication.Id,
            name = "ABC Company",
            environment = "Production",
            identifiers = new[] { new { scheme = "SOME_SCHEME", value = "SOME_VALUE", isPrimary = true } }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var createdData = (await ReadEnvelopeAsync(created)).GetProperty("data");
        Assert.Equal(["id", "clientApplicationId", "name", "environment", "isActive", "identifiers", "createdAt"], PropertyNames(createdData));
        Assert.Equal(["id", "scheme", "value", "isPrimary"], PropertyNames(createdData.GetProperty("identifiers")[0]));

        var id = createdData.GetProperty("id").GetGuid();
        Assert.EndsWith($"/api/participants/{id}", created.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
        var fetched = await host.Client.GetAsync($"/api/participants/{id}");
        var envelope = await ReadEnvelopeAsync(fetched);

        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        Assert.Equal("Participant retrieved successfully.", envelope.GetProperty("message").GetString());
        Assert.Equal("Production", envelope.GetProperty("data").GetProperty("environment").GetString());
    }

    [Fact]
    public async Task CreateParticipant_InvalidRequest_Returns400_FromValidationPipeline()
    {
        await using var host = await StartAsync();

        var response = await host.Client.PostAsJsonAsync("/api/participants", new { name = "ABC", environment = "Test", identifiers = Array.Empty<object>() });
        var envelope = await ReadEnvelopeAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Request validation failed.", envelope.GetProperty("message").GetString());
        var errors = envelope.GetProperty("data").GetProperty("errors");
        Assert.True(errors.TryGetProperty("clientApplicationId", out _));
        Assert.True(errors.TryGetProperty("identifiers", out _));
        Assert.Empty(_participants.Items);
    }

    [Fact]
    public async Task GetParticipant_Missing_Returns404Envelope()
    {
        await using var host = await StartAsync();

        var response = await host.Client.GetAsync($"/api/participants/{Guid.NewGuid()}");
        var envelope = await ReadEnvelopeAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Participant was not found.", envelope.GetProperty("message").GetString());
    }

    [Fact]
    public async Task AddCapability_Returns201_AndParticipantGetOmitsParticipantIdOnCapabilities()
    {
        await using var host = await StartAsync();
        var participant = _participants.Seed(Guid.NewGuid());

        var response = await host.Client.PostAsJsonAsync($"/api/participants/{participant.Id}/capabilities", new
        {
            documentType = "DOC",
            processId = "PROC",
            transportProfile = "PROFILE",
            endpointUrl = "https://ap.example.com/as4",
            certificateId = (Guid?)null
        });
        var envelope = await ReadEnvelopeAsync(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Participant capability added successfully.", envelope.GetProperty("message").GetString());
        var data = envelope.GetProperty("data");
        Assert.Equal(participant.Id, data.GetProperty("participantId").GetGuid());
        Assert.Equal(
            ["id", "participantId", "documentType", "processId", "transportProfile", "endpointUrl", "certificateId", "isActive", "createdAt"],
            PropertyNames(data));

        var fetched = await ReadEnvelopeAsync(await host.Client.GetAsync($"/api/participants/{participant.Id}"));
        var capability = Assert.Single(fetched.GetProperty("data").GetProperty("capabilities").EnumerateArray());
        Assert.Equal(
            ["id", "documentType", "processId", "transportProfile", "endpointUrl", "certificateId", "isActive", "createdAt", "updatedAt"],
            PropertyNames(capability));
    }
}
