using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery;

/// <summary>
/// A classified discovery failure. <see cref="SafeMessage"/> never contains identifier values or raw technical details;
/// those stay in <see cref="Exception.InnerException"/> for the application log.
/// </summary>
public sealed class DbnDiscoveryException(DbnDiscoveryFailureKind kind, string safeMessage, Exception? innerException = null)
    : Exception(safeMessage, innerException)
{
    public DbnDiscoveryFailureKind Kind { get; } = kind;

    public string SafeMessage { get; } = safeMessage;

    /// <summary>Transient network conditions; everything else means the receiver or its metadata must change first.</summary>
    public bool IsRetryable => Kind is DbnDiscoveryFailureKind.DnsTechnicalFailure or DbnDiscoveryFailureKind.SmpUnavailable;
}
