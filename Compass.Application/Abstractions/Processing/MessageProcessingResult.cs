using Compass.Domain.Enums;

namespace Compass.Application.Abstractions.Processing;

/// <summary>
/// What an <see cref="IOutboundMessageProcessor"/> reports back to the worker. Created only through the factory
/// methods, which reject statuses a processing run must never end in.
/// </summary>
public sealed class MessageProcessingResult
{
    private MessageProcessingResult(MessageProcessingOutcome outcome, MessageStatus? status, string? errorCode, string? errorMessage)
    {
        Outcome = outcome;
        Status = status;
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
    }

    public MessageProcessingOutcome Outcome { get; }

    /// <summary>Target status for success and terminal failure; null for a retryable failure (the worker decides).</summary>
    public MessageStatus? Status { get; }

    public string? ErrorCode { get; }

    public string? ErrorMessage { get; }

    public static MessageProcessingResult Succeeded(MessageStatus status) =>
        new(MessageProcessingOutcome.Succeeded, EnsureFinal(status), null, null);

    public static MessageProcessingResult RetryableFailure(string errorCode, string errorMessage) =>
        new(MessageProcessingOutcome.RetryableFailure, null, EnsureText(errorCode), EnsureText(errorMessage));

    public static MessageProcessingResult TerminalFailure(MessageStatus status, string errorCode, string errorMessage) =>
        new(MessageProcessingOutcome.TerminalFailure, EnsureFinal(status), EnsureText(errorCode), EnsureText(errorMessage));

    // Queued, Processing and RetryPending are owned by the queue/worker and can never be the result of a run.
    private static MessageStatus EnsureFinal(MessageStatus status) =>
        Enum.IsDefined(status) && status is not (MessageStatus.Queued or MessageStatus.Processing or MessageStatus.RetryPending)
            ? status
            : throw new ArgumentOutOfRangeException(nameof(status), status, "A processing result cannot end in this message status.");

    private static string EnsureText(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return value;
    }
}
