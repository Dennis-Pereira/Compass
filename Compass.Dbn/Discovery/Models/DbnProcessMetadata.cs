namespace Compass.Dbn.Discovery.Models;

/// <summary>One ProcessMetadata group: its processes and either endpoints or a Redirect (never both, never neither).</summary>
public sealed record DbnProcessMetadata(
    IReadOnlyList<DbnIdentifier> Processes,
    IReadOnlyList<DbnSmpEndpoint> Endpoints,
    string? RedirectPublisherUri);
