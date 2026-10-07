namespace Compass.Application.Abstractions.Processing;

public enum MessageProcessingOutcome
{
    Succeeded,
    RetryableFailure,
    TerminalFailure
}
