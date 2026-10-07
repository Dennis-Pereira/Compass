namespace Compass.Application.Abstractions.Processing;

/// <summary>
/// Performs the actual outbound processing of one claimed message (discovery, document, delivery).
/// The real implementation belongs to a later DBN task; until one is registered the worker does not claim messages.
/// </summary>
public interface IOutboundMessageProcessor
{
    Task<MessageProcessingResult> ProcessAsync(Guid messageId, CancellationToken cancellationToken);
}
