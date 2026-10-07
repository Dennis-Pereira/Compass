namespace Compass.Application.Abstractions.Persistence;

public enum MessageClaimResult
{
    /// <summary>Another worker claimed it first, or it is no longer eligible.</summary>
    NotClaimed,

    /// <summary>A queued or due retry message was claimed.</summary>
    Claimed,

    /// <summary>A processing message whose previous lease had expired was claimed again.</summary>
    ReclaimedExpiredLease
}
