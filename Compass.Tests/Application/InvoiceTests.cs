using System.Text.Json;
using Compass.Application.Exceptions;
using Compass.Application.Invoices.Commands;
using Compass.Application.Invoices.Models;
using Compass.Application.Invoices.Queries;
using Compass.Application.Invoices.Validators;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Compass.Tests.Application;

public class InvoiceTests
{
    private const string InvoiceDataJson = """{ "lines": [ { "description": "Widget", "amount": 1250.50 } ], "note": "keep  spacing" }""";

    private readonly FakeClientApplicationRepository _clientApplications = new();
    private readonly FakeParticipantRepository _participants = new();
    private readonly FakeInvoiceRepository _invoices = new();
    private readonly FakeMessageRepository _messages = new();
    private readonly FakeAuditEventRepository _auditEvents = new();
    private readonly FakeUnitOfWork _unitOfWork = new();

    private CreateOutboundInvoiceCommandHandler CreateHandler() => new(
        _clientApplications, _participants, _invoices, _messages, _auditEvents, _unitOfWork,
        NullLogger<CreateOutboundInvoiceCommandHandler>.Instance);

    private static CreateOutboundInvoiceCommand Command(
        Guid clientApplicationId,
        Guid senderParticipantId,
        string? externalInvoiceId = " ERP-INV-10001 ",
        string? scheme = " US:EIN ",
        string? value = " 123456789 ",
        string? invoiceNumber = " INV-10001 ",
        string? currency = " usd ",
        decimal totalAmount = 1250.50m,
        string invoiceDataJson = InvoiceDataJson,
        Guid? correlationId = null) =>
        new(clientApplicationId, externalInvoiceId, senderParticipantId, scheme, value, invoiceNumber, currency, totalAmount,
            JsonDocument.Parse(invoiceDataJson).RootElement, correlationId ?? Guid.NewGuid());

    private (ClientApplication Client, Participant Sender) SeedSender(bool clientActive = true, bool senderActive = true)
    {
        var client = _clientApplications.Seed(clientActive);
        var sender = _participants.Seed(client.Id, senderActive);
        sender.Environment = CompassEnvironment.Production;
        return (client, sender);
    }

    private static IEnumerable<string> Errors(CreateOutboundInvoiceCommand command) =>
        new CreateOutboundInvoiceCommandValidator().Validate(command).Errors.Select(e => e.PropertyName);

    // ---- Validation ----

    [Fact]
    public void Validation_ValidCommand_Passes()
    {
        Assert.Empty(Errors(Command(Guid.NewGuid(), Guid.NewGuid())));
    }

    [Fact]
    public void Validation_EmptyObjectInvoiceData_Passes()
    {
        Assert.Empty(Errors(Command(Guid.NewGuid(), Guid.NewGuid(), invoiceDataJson: "{}")));
    }

    [Fact]
    public void Validation_EmptyIds_Fail()
    {
        Assert.Equal(["ClientApplicationId", "SenderParticipantId", "CorrelationId"],
            Errors(Command(Guid.Empty, Guid.Empty, correlationId: Guid.Empty)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Validation_MissingTextFields_Fail(string? missing)
    {
        var command = Command(Guid.NewGuid(), Guid.NewGuid(),
            externalInvoiceId: missing, scheme: missing, value: missing, invoiceNumber: missing, currency: missing);

        Assert.Equal(["ExternalInvoiceId", "ReceiverIdentifier.Scheme", "ReceiverIdentifier.Value", "InvoiceNumber", "Currency"],
            Errors(command));
    }

    [Fact]
    public void Validation_ExternalInvoiceIdTooLong_Fails()
    {
        Assert.Equal(["ExternalInvoiceId"], Errors(Command(Guid.NewGuid(), Guid.NewGuid(), externalInvoiceId: new string('x', 201))));
    }

    [Theory]
    [InlineData("US")]
    [InlineData("USDX")]
    public void Validation_CurrencyNotThreeCharacters_Fails(string currency)
    {
        Assert.Equal(["Currency"], Errors(Command(Guid.NewGuid(), Guid.NewGuid(), currency: currency)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10.555)]
    public void Validation_InvalidTotalAmount_Fails(decimal totalAmount)
    {
        Assert.Equal(["TotalAmount"], Errors(Command(Guid.NewGuid(), Guid.NewGuid(), totalAmount: totalAmount)));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("null")]
    public void Validation_InvoiceDataNotObject_Fails(string json)
    {
        Assert.Equal(["InvoiceData"], Errors(Command(Guid.NewGuid(), Guid.NewGuid(), invoiceDataJson: json)));
    }

    [Fact]
    public void Validation_MissingInvoiceData_Fails()
    {
        var command = Command(Guid.NewGuid(), Guid.NewGuid()) with { InvoiceData = default };

        Assert.Equal(["InvoiceData"], Errors(command));
    }

    // ---- CreateOutboundInvoice handler ----

    [Fact]
    public async Task Create_ValidInvoice_PersistsInvoiceMessageAndAuditEventInOneSave()
    {
        var (client, sender) = SeedSender();
        var correlationId = Guid.NewGuid();

        var result = await CreateHandler().Handle(Command(client.Id, sender.Id, correlationId: correlationId), default);

        Assert.Equal(1, _unitOfWork.SaveCount);

        var invoice = Assert.Single(_invoices.Items);
        Assert.Equal(client.Id, invoice.ClientApplicationId);
        Assert.Equal(sender.Id, invoice.SenderParticipantId);
        Assert.Equal(("ERP-INV-10001", "INV-10001"), (invoice.ExternalInvoiceId, invoice.InvoiceNumber));
        Assert.Equal(("US:EIN", "123456789"), (invoice.ReceiverIdentifierScheme, invoice.ReceiverIdentifierValue));
        Assert.Equal(InvoiceDirection.Outbound, invoice.Direction);
        Assert.Equal(InvoiceStatus.Queued, invoice.Status);
        Assert.Equal("USD", invoice.Currency);
        Assert.Equal(1250.50m, invoice.TotalAmount);
        Assert.Equal(InvoiceDataJson, invoice.RequestPayloadJson);
        Assert.Null(invoice.UpdatedAt);

        var message = Assert.Single(_messages.Items);
        Assert.Equal(invoice.Id, message.InvoiceId);
        Assert.Equal(correlationId, message.CorrelationId);
        Assert.Equal(MessageDirection.Outbound, message.Direction);
        Assert.Equal(MessageStatus.Queued, message.Status);
        Assert.Equal(CompassEnvironment.Production, message.Environment);
        Assert.Equal("EXISTING_VALUE", message.SenderParticipantIdentifier);
        Assert.Equal("123456789", message.ReceiverParticipantIdentifier);
        Assert.Equal(0, message.RetryCount);
        Assert.Equal(invoice.CreatedAt, message.QueuedAt);
        Assert.Equal(invoice.CreatedAt, message.CreatedAt);
        Assert.Null(message.DbnMessageId);
        Assert.Null(message.SmpUrl);
        Assert.Null(message.As4Endpoint);
        Assert.Null(message.DocumentType);
        Assert.Null(message.ProcessId);
        Assert.Null(message.NextRetryAt);
        Assert.Null(message.SentAt);

        var audit = Assert.Single(_auditEvents.Items);
        Assert.Equal("OutboundInvoiceAccepted", audit.EventType);
        Assert.Equal("Outbound invoice accepted for processing.", audit.Description);
        Assert.Equal(invoice.Id, audit.InvoiceId);
        Assert.Equal(message.Id, audit.MessageId);
        Assert.Equal(correlationId, audit.CorrelationId);
        Assert.Null(audit.MetadataJson);
        Assert.Equal(invoice.CreatedAt, audit.CreatedAt);

        Assert.Equal(new AcceptedInvoiceDto(invoice.Id, message.Id, "ERP-INV-10001", InvoiceStatus.Queued, correlationId, invoice.CreatedAt), result);
    }

    [Fact]
    public async Task Create_MissingClientApplication_ThrowsNotFound()
    {
        await AssertRejected<NotFoundException>(Command(Guid.NewGuid(), Guid.NewGuid()), "Client application was not found.");
    }

    [Fact]
    public async Task Create_InactiveClientApplication_ThrowsConflict()
    {
        var (client, sender) = SeedSender(clientActive: false);

        await AssertRejected<ConflictException>(Command(client.Id, sender.Id), "Client application is inactive.");
    }

    [Fact]
    public async Task Create_MissingSender_ThrowsNotFound()
    {
        var (client, _) = SeedSender();

        await AssertRejected<NotFoundException>(Command(client.Id, Guid.NewGuid()), "Sender participant was not found.");
    }

    [Fact]
    public async Task Create_InactiveSender_ThrowsConflict()
    {
        var (client, sender) = SeedSender(senderActive: false);

        await AssertRejected<ConflictException>(Command(client.Id, sender.Id), "Sender participant is inactive.");
    }

    [Fact]
    public async Task Create_SenderOfAnotherClientApplication_ThrowsConflict()
    {
        var (_, sender) = SeedSender();
        var otherClient = _clientApplications.Seed();

        await AssertRejected<ConflictException>(Command(otherClient.Id, sender.Id),
            "Sender participant does not belong to the specified client application.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Create_SenderWithoutExactlyOnePrimaryIdentifier_ThrowsConflict(int primaryCount)
    {
        var (client, sender) = SeedSender();
        sender.Identifiers.Clear();
        for (var i = 0; i < Math.Max(primaryCount, 1); i++)
        {
            sender.Identifiers.Add(new ParticipantIdentifier
            {
                Id = Guid.NewGuid(), ParticipantId = sender.Id, Scheme = "S", Value = $"V{i}", IsPrimary = i < primaryCount, CreatedAt = DateTimeOffset.UtcNow
            });
        }

        await AssertRejected<ConflictException>(Command(client.Id, sender.Id),
            "Sender participant does not have exactly one primary identifier.");
    }

    [Fact]
    public async Task Create_DuplicateExternalInvoiceId_ThrowsConflict()
    {
        var (client, sender) = SeedSender();
        await CreateHandler().Handle(Command(client.Id, sender.Id), default);

        await AssertRejected<ConflictException>(Command(client.Id, sender.Id, externalInvoiceId: "ERP-INV-10001"),
            "An invoice with the same external invoice ID already exists.", expectedSaves: 1);
    }

    private async Task AssertRejected<TException>(CreateOutboundInvoiceCommand command, string message, int expectedSaves = 0)
        where TException : Exception
    {
        var exception = await Assert.ThrowsAsync<TException>(() => CreateHandler().Handle(command, default));

        Assert.Equal(message, exception.Message);
        Assert.Equal(expectedSaves, _unitOfWork.SaveCount);
        Assert.Equal(expectedSaves, _messages.Items.Count);
        Assert.Equal(expectedSaves, _auditEvents.Items.Count);
    }

    // ---- GetInvoice ----

    [Fact]
    public async Task GetInvoice_Existing_ReturnsDto()
    {
        var (client, sender) = SeedSender();
        var accepted = await CreateHandler().Handle(Command(client.Id, sender.Id), default);

        var result = await new GetInvoiceQueryHandler(_invoices).Handle(new GetInvoiceQuery(accepted.InvoiceId), default);

        Assert.Equal(InvoiceDto.From(_invoices.Items[0]), result);
        Assert.Equal((InvoiceStatus.Queued, InvoiceDirection.Outbound, "USD"), (result.Status, result.Direction, result.Currency));
    }

    [Fact]
    public async Task GetInvoice_Missing_ThrowsNotFound()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            new GetInvoiceQueryHandler(_invoices).Handle(new GetInvoiceQuery(Guid.NewGuid()), default));

        Assert.Equal("Invoice was not found.", exception.Message);
    }
}
