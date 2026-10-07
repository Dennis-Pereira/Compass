using System.Diagnostics;
using Compass.Application.Abstractions.Persistence;
using Compass.Application.Abstractions.Processing;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Context;

namespace Compass.Infrastructure.BackgroundProcessing;

/// <summary>
/// Polls the Messages table for claimable outbound messages, claims each one atomically under a lease,
/// hands it to the single registered <see cref="IOutboundMessageProcessor"/> and records the outcome
/// (success, retry with backoff, dead letter or terminal failure).
/// </summary>
public sealed class OutboundMessageWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<MessageProcessingOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboundMessageWorker> logger) : BackgroundService
{
    internal const string UnexpectedErrorCode = "UNEXPECTED_PROCESSING_ERROR";
    internal const string UnexpectedErrorMessage = "An unexpected error occurred while processing the message.";

    private const int ErrorCodeMaxLength = 200;
    private const int ErrorMessageMaxLength = 4000;

    private readonly MessageProcessingOptions _options = options.Value;
    private int? _lastReportedProcessorCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Outbound message worker started. Enabled: {Enabled}", _options.Enabled);

        try
        {
            if (!_options.Enabled)
            {
                // Nothing is queried or claimed while disabled.
                await Task.Delay(Timeout.InfiniteTimeSpan, timeProvider, stoppingToken);
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                var claimedCount = 0;
                try
                {
                    claimedCount = await RunCycleAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    // E.g. database unavailable: keep the worker alive and try again after the poll interval.
                    logger.LogError(exception, "Outbound message processing cycle failed");
                }

                // A full batch suggests more work is waiting; otherwise wait before polling again.
                if (claimedCount < _options.BatchSize)
                {
                    await Task.Delay(TimeSpan.FromSeconds(_options.PollIntervalSeconds), timeProvider, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown. Messages being processed keep their lease and are recovered after it expires.
        }

        logger.LogInformation("Outbound message worker stopped");
    }

    /// <summary>One poll: find eligible messages and process each one that this worker manages to claim.</summary>
    internal async Task<int> RunCycleAsync(CancellationToken cancellationToken)
    {
        if (!HasSingleProcessor())
        {
            return 0;
        }

        IReadOnlyList<Guid> candidates;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            candidates = await scope.ServiceProvider.GetRequiredService<IMessageRepository>()
                .GetEligibleOutboundMessageIdsAsync(timeProvider.GetUtcNow(), _options.BatchSize, cancellationToken);
        }

        if (candidates.Count == 0)
        {
            logger.LogDebug("No outbound messages eligible for processing");
            return 0;
        }

        var claimedCount = 0;
        foreach (var messageId in candidates)
        {
            if (await ProcessMessageAsync(messageId, cancellationToken))
            {
                claimedCount++;
            }
        }

        return claimedCount;
    }

    internal static TimeSpan CalculateRetryDelay(int retryNumber, MessageProcessingOptions options)
    {
        var seconds = options.RetryBaseDelaySeconds * Math.Pow(2, retryNumber - 1);
        return TimeSpan.FromSeconds(Math.Min(seconds, options.RetryMaxDelaySeconds));
    }

    // Without exactly one processor nothing is claimed: queued work must not be consumed by a missing or ambiguous processor.
    private bool HasSingleProcessor()
    {
        using var scope = scopeFactory.CreateScope();
        var count = scope.ServiceProvider.GetServices<IOutboundMessageProcessor>().Count();

        if (count != _lastReportedProcessorCount && count != 1)
        {
            logger.LogError(
                "Message processing is enabled but {ProcessorCount} outbound message processors are registered; exactly one is required. No messages will be claimed",
                count);
        }

        _lastReportedProcessorCount = count;
        return count == 1;
    }

    /// <summary>Claims and processes one message in its own scope. Returns whether this worker claimed it.</summary>
    private async Task<bool> ProcessMessageAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var messages = scope.ServiceProvider.GetRequiredService<IMessageRepository>();

        var processingToken = Guid.NewGuid();
        var claimedAt = timeProvider.GetUtcNow();
        var claim = await messages.TryClaimAsync(
            messageId, processingToken, claimedAt, claimedAt.AddSeconds(_options.LeaseDurationSeconds), cancellationToken);

        if (claim == MessageClaimResult.NotClaimed)
        {
            logger.LogDebug("Outbound message {MessageId} was not claimed; it was taken by another worker or is no longer eligible", messageId);
            return false;
        }

        var message = await messages.GetByIdForProcessingAsync(messageId, processingToken, cancellationToken);
        if (message is null)
        {
            logger.LogWarning("Claimed outbound message {MessageId} could not be loaded with its processing token; skipping", messageId);
            return true;
        }

        // No HTTP request here: carry the stored correlation into every log written while processing this message.
        using (LogContext.PushProperty("CorrelationId", message.CorrelationId))
        using (LogContext.PushProperty("MessageId", message.Id))
        using (LogContext.PushProperty("InvoiceId", message.InvoiceId))
        {
            if (claim == MessageClaimResult.ReclaimedExpiredLease)
            {
                logger.LogWarning("Outbound message {MessageId} reclaimed after its previous processing lease expired", message.Id);
            }

            logger.LogInformation("Outbound message {MessageId} claimed for processing", message.Id);

            var stopwatch = Stopwatch.StartNew();
            var result = await RunProcessorAsync(scope.ServiceProvider, message.Id, cancellationToken);

            Apply(message, result, timeProvider.GetUtcNow());

            try
            {
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Our lease expired and another worker reclaimed the message; its state is no longer ours to write.
                logger.LogWarning("Processing claim for message {MessageId} was lost", message.Id);
                return true;
            }

            LogOutcome(message, result, stopwatch.Elapsed);
        }

        return true;
    }

    private async Task<MessageProcessingResult> RunProcessorAsync(IServiceProvider services, Guid messageId, CancellationToken cancellationToken)
    {
        try
        {
            return await services.GetRequiredService<IOutboundMessageProcessor>().ProcessAsync(messageId, cancellationToken)
                ?? throw new InvalidOperationException("The outbound message processor returned no result.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown is not a processing failure; leave the message as is and let its lease expire.
            throw;
        }
        catch (Exception exception)
        {
            // Full details go to the application log only; the message stores a generic, safe error.
            logger.LogError(exception, "Unexpected error while processing outbound message {MessageId}", messageId);
            return MessageProcessingResult.RetryableFailure(UnexpectedErrorCode, UnexpectedErrorMessage);
        }
    }

    private void Apply(Message message, MessageProcessingResult result, DateTimeOffset now)
    {
        message.ProcessingToken = null;
        message.ProcessingStartedAt = null;
        message.ProcessingLeaseUntil = null;
        message.NextRetryAt = null;

        switch (result.Outcome)
        {
            case MessageProcessingOutcome.Succeeded:
                message.Status = result.Status!.Value;
                message.LastErrorCode = null;
                message.LastErrorMessage = null;
                if (message.Status == MessageStatus.Completed)
                {
                    message.CompletedAt = now;
                }
                break;

            case MessageProcessingOutcome.RetryableFailure when message.RetryCount < _options.MaxRetryCount:
                message.RetryCount++;
                message.Status = MessageStatus.RetryPending;
                message.NextRetryAt = now + CalculateRetryDelay(message.RetryCount, _options);
                SetError(message, result);
                break;

            case MessageProcessingOutcome.RetryableFailure:
                message.Status = MessageStatus.DeadLetter;
                SetError(message, result);
                break;

            case MessageProcessingOutcome.TerminalFailure:
                message.Status = result.Status!.Value;
                SetError(message, result);
                break;
        }
    }

    private static void SetError(Message message, MessageProcessingResult result)
    {
        message.LastErrorCode = Truncate(result.ErrorCode, ErrorCodeMaxLength);
        message.LastErrorMessage = Truncate(result.ErrorMessage, ErrorMessageMaxLength);
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is { Length: > 0 } && value.Length > maxLength ? value[..maxLength] : value;

    private void LogOutcome(Message message, MessageProcessingResult result, TimeSpan duration)
    {
        if (result.Outcome == MessageProcessingOutcome.Succeeded)
        {
            logger.LogInformation(
                "Outbound message {MessageId} processed with status {Status} in {DurationMs} ms",
                message.Id, message.Status, (long)duration.TotalMilliseconds);
        }
        else if (result.Outcome == MessageProcessingOutcome.TerminalFailure)
        {
            logger.LogWarning(
                "Outbound message {MessageId} ended with terminal status {Status} ({ErrorCode})",
                message.Id, message.Status, message.LastErrorCode);
        }
        else if (message.Status == MessageStatus.RetryPending)
        {
            logger.LogWarning(
                "Outbound message {MessageId} scheduled for retry {RetryCount} at {NextRetryAt} ({ErrorCode})",
                message.Id, message.RetryCount, message.NextRetryAt, message.LastErrorCode);
        }
        else
        {
            logger.LogError(
                "Outbound message {MessageId} moved to dead letter after {RetryCount} retries ({ErrorCode})",
                message.Id, message.RetryCount, message.LastErrorCode);
        }
    }
}
