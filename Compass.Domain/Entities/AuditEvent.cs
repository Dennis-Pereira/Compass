namespace Compass.Domain.Entities;

/// <summary>Durable lifecycle/audit record. Not a replacement for the Serilog application log.</summary>
public class AuditEvent
{
    public Guid Id { get; set; }
    public Guid CorrelationId { get; set; }
    public Guid? MessageId { get; set; }
    public Guid? InvoiceId { get; set; }
    public string EventType { get; set; } = null!;
    public string Description { get; set; } = null!;
    public string? MetadataJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Message? Message { get; set; }
    public Invoice? Invoice { get; set; }
}
