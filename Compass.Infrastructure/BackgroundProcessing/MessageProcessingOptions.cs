namespace Compass.Infrastructure.BackgroundProcessing;

public sealed class MessageProcessingOptions
{
    public const string SectionName = "MessageProcessing";

    /// <summary>Off until a real outbound processor exists; queued messages are left untouched while disabled.</summary>
    public bool Enabled { get; set; }

    public int PollIntervalSeconds { get; set; } = 5;

    public int BatchSize { get; set; } = 10;

    /// <summary>How long a claim is owned before another worker may treat it as abandoned and reclaim it.</summary>
    public int LeaseDurationSeconds { get; set; } = 300;

    /// <summary>Retries scheduled after the initial attempt before a retryable failure is dead-lettered.</summary>
    public int MaxRetryCount { get; set; } = 5;

    public int RetryBaseDelaySeconds { get; set; } = 30;

    public int RetryMaxDelaySeconds { get; set; } = 900;
}
