using Compass.Domain.Enums;

namespace Compass.Domain.Entities;

public class Invoice
{
    public Guid Id { get; set; }
    public Guid ClientApplicationId { get; set; }
    public string ExternalInvoiceId { get; set; } = null!;
    public string InvoiceNumber { get; set; } = null!;
    public Guid SenderParticipantId { get; set; }
    public string ReceiverIdentifierScheme { get; set; } = null!;
    public string ReceiverIdentifierValue { get; set; } = null!;
    public InvoiceDirection Direction { get; set; }
    public InvoiceStatus Status { get; set; }
    public string Currency { get; set; } = null!;
    public decimal TotalAmount { get; set; }

    /// <summary>The full canonical invoice request; lines, taxes, addresses etc. are not normalized.</summary>
    public string RequestPayloadJson { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    public ClientApplication ClientApplication { get; set; } = null!;
    public Participant SenderParticipant { get; set; } = null!;
    public List<Message> Messages { get; set; } = [];
}
