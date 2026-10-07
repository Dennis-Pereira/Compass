using Compass.Application.Abstractions.Persistence;
using Compass.Application.Abstractions.Processing;
using Compass.Domain.Entities;
using Compass.Domain.Enums;
using Compass.Infrastructure.BackgroundProcessing;
using Compass.Tests.Api;
using Compass.Tests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace Compass.Tests.Infrastructure;

public class OutboundMessageWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeMessageRepository _messages = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly CapturingLoggerProvider _logs = new();

    private static MessageProcessingOptions Options(bool enabled = true, int maxRetryCount = 5) => new()
    {
        Enabled = enabled,
        PollIntervalSeconds = 5,
        BatchSize = 10,
        LeaseDurationSeconds = 300,
        MaxRetryCount = maxRetryCount,
        RetryBaseDelaySeconds = 30,
        RetryMaxDelaySeconds = 900
    };

    private OutboundMessageWorker CreateWorker(
        MessageProcessingOptions? options = null,
        IOutboundMessageProcessor[]? processors = null,
        ILoggerFactory? loggerFactory = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IMessageRepository>(_messages)
            .AddSingleton<IUnitOfWork>(_unitOfWork);

        foreach (var processor in processors ?? [])
        {
            services.AddSingleton(processor);
        }

        loggerFactory ??= LoggerFactory.Create(b => b.AddProvider(_logs));
        return new OutboundMessageWorker(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(options ?? Options()),
            new FixedTimeProvider(Now),
            loggerFactory.CreateLogger<OutboundMessageWorker>());
    }

    private Task<int> RunOnceAsync(Func<Guid, CancellationToken, Task<MessageProcessingResult>> process, MessageProcessingOptions? options = null) =>
        CreateWorker(options, [new FakeProcessor(process)]).RunCycleAsync(CancellationToken.None);

    private static Task<MessageProcessingResult> Returns(MessageProcessingResult result) => Task.FromResult(result);

    private static void AssertLeaseCleared(Message message)
    {
        Assert.Null(message.ProcessingToken);
        Assert.Null(message.ProcessingStartedAt);
        Assert.Null(message.ProcessingLeaseUntil);
    }

    // ---- Retry delay ----

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(4, 240)]
    [InlineData(5, 480)]
    [InlineData(6, 900)]
    [InlineData(30, 900)]
    public void RetryDelay_IsExponential_AndCapped(int retryNumber, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), OutboundMessageWorker.CalculateRetryDelay(retryNumber, Options()));
    }

    // ---- Outcomes ----

    [Fact]
    public async Task Success_ClearsLeaseRetryAndErrors_WithoutCompletedAtForNonCompletedStatus()
    {
        var message = _messages.SeedQueued(retryCount: 2, status: MessageStatus.RetryPending);
        message.LastErrorCode = "OLD";
        message.LastErrorMessage = "Old error";

        var claimed = await RunOnceAsync((_, _) => Returns(MessageProcessingResult.Succeeded(MessageStatus.Sent)));

        Assert.Equal(1, claimed);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal(MessageStatus.Sent, message.Status);
        AssertLeaseCleared(message);
        Assert.Null(message.NextRetryAt);
        Assert.Null(message.LastErrorCode);
        Assert.Null(message.LastErrorMessage);
        Assert.Null(message.CompletedAt);
        Assert.Null(message.SentAt);
        Assert.Equal(2, message.RetryCount);
    }

    [Fact]
    public async Task Success_Completed_SetsCompletedAt()
    {
        var message = _messages.SeedQueued();

        await RunOnceAsync((_, _) => Returns(MessageProcessingResult.Succeeded(MessageStatus.Completed)));

        Assert.Equal(MessageStatus.Completed, message.Status);
        Assert.Equal(Now, message.CompletedAt);
        AssertLeaseCleared(message);
    }

    [Fact]
    public async Task RetryableFailure_IncrementsRetryCount_AndSchedulesNextRetry()
    {
        var message = _messages.SeedQueued();

        await RunOnceAsync((_, _) => Returns(MessageProcessingResult.RetryableFailure("SMP_TIMEOUT", "SMP did not respond.")));

        Assert.Equal(MessageStatus.RetryPending, message.Status);
        Assert.Equal(1, message.RetryCount);
        Assert.Equal(Now.AddSeconds(30), message.NextRetryAt);
        Assert.Equal(("SMP_TIMEOUT", "SMP did not respond."), (message.LastErrorCode, message.LastErrorMessage));
        Assert.Null(message.CompletedAt);
        AssertLeaseCleared(message);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RetryableFailure_AfterMaxRetries_DeadLetters()
    {
        var message = _messages.SeedQueued(retryCount: 5, status: MessageStatus.RetryPending);

        await RunOnceAsync((_, _) => Returns(MessageProcessingResult.RetryableFailure("SMP_TIMEOUT", "SMP did not respond.")));

        Assert.Equal(MessageStatus.DeadLetter, message.Status);
        Assert.Equal(5, message.RetryCount);
        Assert.Null(message.NextRetryAt);
        Assert.Null(message.CompletedAt);
        Assert.Equal("SMP_TIMEOUT", message.LastErrorCode);
        AssertLeaseCleared(message);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("dead letter"));
    }

    [Fact]
    public async Task RetryableFailure_WithZeroMaxRetries_DeadLettersImmediately()
    {
        var message = _messages.SeedQueued();

        await RunOnceAsync((_, _) => Returns(MessageProcessingResult.RetryableFailure("E", "Error.")), Options(maxRetryCount: 0));

        Assert.Equal((MessageStatus.DeadLetter, 0), (message.Status, message.RetryCount));
    }

    [Fact]
    public async Task TerminalFailure_UsesSuppliedStatus_WithoutRetry()
    {
        var message = _messages.SeedQueued(retryCount: 2, status: MessageStatus.RetryPending);

        await RunOnceAsync((_, _) => Returns(MessageProcessingResult.TerminalFailure(MessageStatus.Rejected, "REJECTED", "Receiver rejected the document.")));

        Assert.Equal(MessageStatus.Rejected, message.Status);
        Assert.Equal(2, message.RetryCount);
        Assert.Null(message.NextRetryAt);
        Assert.Null(message.CompletedAt);
        Assert.Equal(("REJECTED", "Receiver rejected the document."), (message.LastErrorCode, message.LastErrorMessage));
        AssertLeaseCleared(message);
    }

    [Fact]
    public async Task UnexpectedProcessorException_IsHandledAsRetryable_WithGenericStoredError()
    {
        var message = _messages.SeedQueued();
        var exception = new InvalidOperationException("Login failed for user 'sa'. Server=sql01");

        await RunOnceAsync((_, _) => throw exception);

        Assert.Equal((MessageStatus.RetryPending, 1), (message.Status, message.RetryCount));
        Assert.Equal(OutboundMessageWorker.UnexpectedErrorCode, message.LastErrorCode);
        Assert.Equal(OutboundMessageWorker.UnexpectedErrorMessage, message.LastErrorMessage);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Error && ReferenceEquals(e.Exception, exception));
    }

    [Fact]
    public async Task InvalidResultStatus_IsHandledAsUnexpectedError()
    {
        var message = _messages.SeedQueued();

        await RunOnceAsync((_, _) => Returns(MessageProcessingResult.TerminalFailure(MessageStatus.Queued, "X", "Bad status.")));

        Assert.Equal(MessageStatus.RetryPending, message.Status);
        Assert.Equal(OutboundMessageWorker.UnexpectedErrorCode, message.LastErrorCode);
    }

    [Theory]
    [InlineData(MessageStatus.Queued)]
    [InlineData(MessageStatus.Processing)]
    [InlineData(MessageStatus.RetryPending)]
    [InlineData((MessageStatus)999)]
    public void Result_RejectsNonFinalStatuses(MessageStatus status)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MessageProcessingResult.Succeeded(status));
        Assert.Throws<ArgumentOutOfRangeException>(() => MessageProcessingResult.TerminalFailure(status, "E", "Error."));
    }

    [Fact]
    public async Task LongErrors_AreTruncatedToColumnLengths()
    {
        var message = _messages.SeedQueued();

        await RunOnceAsync((_, _) => Returns(MessageProcessingResult.RetryableFailure(new string('c', 300), new string('m', 5000))));

        Assert.Equal(200, message.LastErrorCode!.Length);
        Assert.Equal(4000, message.LastErrorMessage!.Length);
    }

    [Fact]
    public async Task Cancellation_IsNotRecordedAsFailure()
    {
        var message = _messages.SeedQueued();
        using var cts = new CancellationTokenSource();
        var worker = CreateWorker(processors: [new FakeProcessor((_, token) =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return Returns(MessageProcessingResult.Succeeded(MessageStatus.Completed));
        })]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.RunCycleAsync(cts.Token));

        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(MessageStatus.Processing, message.Status);
        Assert.Equal(0, message.RetryCount);
        Assert.NotNull(message.ProcessingLeaseUntil);
    }

    [Fact]
    public async Task LostClaim_OnSave_IsLoggedAndDoesNotFailTheCycle()
    {
        _messages.SeedQueued();
        _unitOfWork.ExceptionOnSave = new DbUpdateConcurrencyException("Row changed.");

        var claimed = await RunOnceAsync((_, _) => Returns(MessageProcessingResult.Succeeded(MessageStatus.Completed)));

        Assert.Equal(1, claimed);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("was lost"));
    }

    // ---- Configuration ----

    [Fact]
    public async Task Disabled_DoesNotQueryOrClaimMessages()
    {
        _messages.SeedQueued();
        var worker = CreateWorker(Options(enabled: false), [new FakeProcessor((_, _) => Returns(MessageProcessingResult.Succeeded(MessageStatus.Completed)))]);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(100);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal((0, 0), (_messages.EligibleQueryCount, _messages.ClaimAttemptCount));
        Assert.Contains(_logs.Entries, e => e.Message == "Outbound message worker started. Enabled: False");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task EnabledWithoutExactlyOneProcessor_DoesNotClaimMessages(int processorCount)
    {
        var message = _messages.SeedQueued();
        var processors = Enumerable.Range(0, processorCount)
            .Select(_ => (IOutboundMessageProcessor)new FakeProcessor((_, _) => Returns(MessageProcessingResult.Succeeded(MessageStatus.Completed))))
            .ToArray();

        var claimed = await CreateWorker(processors: processors).RunCycleAsync(CancellationToken.None);

        Assert.Equal(0, claimed);
        Assert.Equal((0, 0), (_messages.EligibleQueryCount, _messages.ClaimAttemptCount));
        Assert.Equal(MessageStatus.Queued, message.Status);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains($"{processorCount} outbound message processors"));
    }

    // ---- Correlation ----

    [Fact]
    public async Task ProcessingLogs_CarryTheMessagesStoredCorrelationId()
    {
        var message = _messages.SeedQueued();
        var sink = new CollectingSink();
        using var serilog = new Serilog.LoggerConfiguration().MinimumLevel.Debug().Enrich.FromLogContext().WriteTo.Sink(sink).CreateLogger();
        using var loggerFactory = new SerilogLoggerFactory(serilog);
        var processorLogger = loggerFactory.CreateLogger("DownstreamProcessor");

        var worker = CreateWorker(loggerFactory: loggerFactory, processors: [new FakeProcessor((_, _) =>
        {
            processorLogger.LogInformation("Downstream processing step");
            return Returns(MessageProcessingResult.Succeeded(MessageStatus.Completed));
        })]);

        await worker.RunCycleAsync(CancellationToken.None);

        var processingEvents = sink.Events.Where(e => e.MessageTemplate.Text is "Downstream processing step" or "Outbound message {MessageId} claimed for processing").ToList();
        Assert.Equal(2, processingEvents.Count);
        foreach (var logEvent in processingEvents)
        {
            Assert.Equal(message.CorrelationId, ((ScalarValue)logEvent.Properties["CorrelationId"]).Value);
            Assert.Equal(message.Id, ((ScalarValue)logEvent.Properties["MessageId"]).Value);
            Assert.Equal(message.InvoiceId, ((ScalarValue)logEvent.Properties["InvoiceId"]).Value);
        }

        var rendered = string.Join("\n", sink.Events.Select(e => e.RenderMessage() + string.Join(" ", e.Properties.Values)));
        Assert.DoesNotContain("SENDER-VALUE", rendered);
        Assert.DoesNotContain("RECEIVER-VALUE", rendered);
    }

    private sealed class FakeProcessor(Func<Guid, CancellationToken, Task<MessageProcessingResult>> process) : IOutboundMessageProcessor
    {
        public Task<MessageProcessingResult> ProcessAsync(Guid messageId, CancellationToken cancellationToken) => process(messageId, cancellationToken);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
