namespace Compass.Api.Middleware;

public sealed class HttpTrafficLoggingOptions
{
    public const string SectionName = "HttpTrafficLogging";

    /// <summary>Bodies larger than this are not logged. Only affects logging, never the request itself.</summary>
    public int MaxBodySizeBytes { get; set; } = 1048576;
}
