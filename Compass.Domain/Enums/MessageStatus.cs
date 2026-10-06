namespace Compass.Domain.Enums;

public enum MessageStatus
{
    Created,
    Validated,
    Queued,
    Processing,
    Discovering,
    RecipientResolved,
    Sending,
    Sent,
    Acknowledged,
    Completed,
    ValidationFailed,
    DiscoveryFailed,
    UnsupportedDocument,
    CertificateError,
    DeliveryFailed,
    Rejected,
    RetryPending,
    DeadLetter
}
