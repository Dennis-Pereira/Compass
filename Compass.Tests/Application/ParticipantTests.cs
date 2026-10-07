using Compass.Application.Exceptions;
using Compass.Application.Participants.Commands;
using Compass.Application.Participants.Models;
using Compass.Application.Participants.Queries;
using Compass.Application.Participants.Validators;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Compass.Tests.Application;

public class ParticipantTests
{
    private readonly FakeClientApplicationRepository _clientApplications = new();
    private readonly FakeParticipantRepository _participants = new();
    private readonly FakeCertificateRepository _certificates = new();

    private CreateParticipantCommandHandler CreateHandler() =>
        new(_clientApplications, _participants, NullLogger<CreateParticipantCommandHandler>.Instance);

    private AddParticipantCapabilityCommandHandler AddCapabilityHandler() =>
        new(_participants, _certificates, NullLogger<AddParticipantCapabilityCommandHandler>.Instance);

    private static CreateParticipantCommand CreateCommand(Guid clientApplicationId, params CreateParticipantIdentifierDto[] identifiers) =>
        new(clientApplicationId, " ABC Company ", CompassEnvironment.Test,
            identifiers.Length > 0 ? identifiers : [new CreateParticipantIdentifierDto(" SCHEME ", " VALUE ", true)]);

    private static AddParticipantCapabilityCommand CapabilityCommand(Guid participantId, Guid? certificateId = null, string endpointUrl = "https://ap.example.com/as4") =>
        new(participantId, " DOC-TYPE ", " PROCESS ", " PROFILE ", endpointUrl, certificateId);

    // ---- CreateParticipant ----

    [Fact]
    public async Task Create_ValidRequest_CreatesParticipantWithIdentifiers()
    {
        var clientApplication = _clientApplications.Seed();

        var result = await CreateHandler().Handle(CreateCommand(clientApplication.Id), default);

        var saved = Assert.Single(_participants.Items);
        Assert.Equal(1, _participants.SaveCount);
        Assert.Equal(saved.Id, result.Id);
        Assert.Equal(clientApplication.Id, result.ClientApplicationId);
        Assert.Equal("ABC Company", result.Name);
        Assert.Equal(CompassEnvironment.Test, result.Environment);
        Assert.True(result.IsActive);

        var identifier = Assert.Single(result.Identifiers);
        Assert.NotEqual(Guid.Empty, identifier.Id);
        Assert.Equal(("SCHEME", "VALUE", true), (identifier.Scheme, identifier.Value, identifier.IsPrimary));
    }

    [Fact]
    public async Task Create_MissingClientApplication_ThrowsNotFound()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => CreateHandler().Handle(CreateCommand(Guid.NewGuid()), default));

        Assert.Equal("Client application was not found.", exception.Message);
    }

    [Fact]
    public async Task Create_InactiveClientApplication_ThrowsConflict()
    {
        var clientApplication = _clientApplications.Seed(isActive: false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => CreateHandler().Handle(CreateCommand(clientApplication.Id), default));

        Assert.Equal("Client application is inactive.", exception.Message);
        Assert.Empty(_participants.Items);
    }

    [Fact]
    public async Task Create_IdentifierAlreadyRegistered_ThrowsConflict()
    {
        var clientApplication = _clientApplications.Seed();
        _participants.Seed(clientApplication.Id);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => CreateHandler().Handle(
            CreateCommand(clientApplication.Id, new CreateParticipantIdentifierDto("scheme", "existing_value", true)), default));

        Assert.Equal("One or more participant identifiers are already registered.", exception.Message);
        Assert.Equal(0, _participants.SaveCount);
    }

    [Fact]
    public void Create_NoIdentifiers_FailsValidation()
    {
        var command = new CreateParticipantCommand(Guid.NewGuid(), "ABC", CompassEnvironment.Test, []);

        var error = Assert.Single(new CreateParticipantCommandValidator().Validate(command).Errors);

        Assert.Equal("Identifiers", error.PropertyName);
        Assert.Equal("At least one identifier is required.", error.ErrorMessage);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Create_NotExactlyOnePrimary_FailsValidation(bool firstPrimary, bool secondPrimary)
    {
        var command = CreateCommand(Guid.NewGuid(),
            new CreateParticipantIdentifierDto("S", "V1", firstPrimary),
            new CreateParticipantIdentifierDto("S", "V2", secondPrimary));

        var error = Assert.Single(new CreateParticipantCommandValidator().Validate(command).Errors);

        Assert.Equal("Exactly one identifier must be primary.", error.ErrorMessage);
    }

    [Fact]
    public void Create_DuplicateIdentifiersInRequest_FailsValidation()
    {
        var command = CreateCommand(Guid.NewGuid(),
            new CreateParticipantIdentifierDto("S", "VALUE", true),
            new CreateParticipantIdentifierDto(" s ", "value", false));

        var error = Assert.Single(new CreateParticipantCommandValidator().Validate(command).Errors);

        Assert.Equal("Duplicate identifiers (same scheme and value) are not allowed.", error.ErrorMessage);
    }

    [Fact]
    public void Create_InvalidFields_FailValidation()
    {
        var command = new CreateParticipantCommand(Guid.Empty, " ", null,
            [new CreateParticipantIdentifierDto("", new string('v', 251), true)]);

        var properties = new CreateParticipantCommandValidator().Validate(command).Errors.Select(e => e.PropertyName);

        Assert.Equal(["ClientApplicationId", "Name", "Environment", "Identifiers[0].Scheme", "Identifiers[0].Value"], properties);
    }

    // ---- GetParticipant ----

    [Fact]
    public async Task Get_Existing_ReturnsIdentifiersAndCapabilities()
    {
        var participant = _participants.Seed(Guid.NewGuid());
        participant.Capabilities.Add(new ParticipantCapability
        {
            Id = Guid.NewGuid(),
            ParticipantId = participant.Id,
            DocumentType = "DOC",
            ProcessId = "PROC",
            TransportProfile = "PROFILE",
            EndpointUrl = "https://ap.example.com",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        });

        var result = await new GetParticipantQueryHandler(_participants).Handle(new GetParticipantQuery(participant.Id), default);

        Assert.Equal(participant.Id, result.Id);
        Assert.Equal("EXISTING_VALUE", Assert.Single(result.Identifiers).Value);
        Assert.Equal("DOC", Assert.Single(result.Capabilities).DocumentType);
    }

    [Fact]
    public async Task Get_Missing_ThrowsNotFound()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            new GetParticipantQueryHandler(_participants).Handle(new GetParticipantQuery(Guid.NewGuid()), default));

        Assert.Equal("Participant was not found.", exception.Message);
    }

    // ---- AddParticipantCapability ----

    [Fact]
    public async Task AddCapability_ValidRequest_AddsActiveTrimmedCapability()
    {
        var participant = _participants.Seed(Guid.NewGuid());
        var certificateId = Guid.NewGuid();
        _certificates.Ids.Add(certificateId);

        var result = await AddCapabilityHandler().Handle(CapabilityCommand(participant.Id, certificateId), default);

        var saved = Assert.Single(participant.Capabilities);
        Assert.Equal(1, _participants.SaveCount);
        Assert.Equal(saved.Id, result.Id);
        Assert.Equal(participant.Id, result.ParticipantId);
        Assert.Equal(("DOC-TYPE", "PROCESS", "PROFILE"), (result.DocumentType, result.ProcessId, result.TransportProfile));
        Assert.Equal("https://ap.example.com/as4", result.EndpointUrl);
        Assert.Equal(certificateId, result.CertificateId);
        Assert.True(result.IsActive);
    }

    [Fact]
    public async Task AddCapability_MissingParticipant_ThrowsNotFound()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => AddCapabilityHandler().Handle(CapabilityCommand(Guid.NewGuid()), default));

        Assert.Equal("Participant was not found.", exception.Message);
    }

    [Fact]
    public async Task AddCapability_InactiveParticipant_ThrowsConflict()
    {
        var participant = _participants.Seed(Guid.NewGuid(), isActive: false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => AddCapabilityHandler().Handle(CapabilityCommand(participant.Id), default));

        Assert.Equal("Participant is inactive.", exception.Message);
    }

    [Fact]
    public async Task AddCapability_Duplicate_ThrowsConflict()
    {
        var participant = _participants.Seed(Guid.NewGuid());
        await AddCapabilityHandler().Handle(CapabilityCommand(participant.Id), default);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            AddCapabilityHandler().Handle(CapabilityCommand(participant.Id, endpointUrl: "https://other.example.com"), default));

        Assert.Equal("The participant capability already exists.", exception.Message);
        Assert.Single(participant.Capabilities);
    }

    [Fact]
    public async Task AddCapability_MissingCertificate_ThrowsNotFound()
    {
        var participant = _participants.Seed(Guid.NewGuid());

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            AddCapabilityHandler().Handle(CapabilityCommand(participant.Id, certificateId: Guid.NewGuid()), default));

        Assert.Equal("Certificate was not found.", exception.Message);
        Assert.Empty(participant.Capabilities);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("/relative/path")]
    [InlineData("C:\\local\\file")]
    public void AddCapability_InvalidEndpointUrl_FailsValidation(string endpointUrl)
    {
        var error = Assert.Single(new AddParticipantCapabilityCommandValidator().Validate(CapabilityCommand(Guid.NewGuid(), endpointUrl: endpointUrl)).Errors);

        Assert.Equal("EndpointUrl", error.PropertyName);
    }
}
