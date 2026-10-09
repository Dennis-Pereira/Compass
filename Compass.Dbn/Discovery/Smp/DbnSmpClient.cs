using System.Net;
using Compass.Dbn.Discovery.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Compass.Dbn.Discovery.Smp;

/// <summary>
/// SMP REST client (OASIS SMP 2.0 §5.4). Responses are size-bounded, HTTP 3xx is never followed
/// (SMP Profile v1.0 §6) and bodies are never logged.
/// </summary>
public sealed class DbnSmpClient(
    IHttpClientFactory httpClientFactory,
    IOptions<DbnDiscoveryOptions> options,
    TimeProvider timeProvider,
    ILogger<DbnSmpClient> logger) : IDbnSmpClient
{
    public const string HttpClientName = "DbnSmp";

    private readonly DbnDiscoveryOptions _options = options.Value;

    public async Task<DbnServiceGroup> GetServiceGroupAsync(Uri smpBaseUri, DbnIdentifier participantIdentifier, CancellationToken cancellationToken)
    {
        var content = await GetAsync(BuildServiceGroupUri(smpBaseUri, participantIdentifier),
            DbnDiscoveryFailureKind.ParticipantNotRegistered, "The participant is not registered on its SMP.", cancellationToken);

        var serviceGroup = DbnSmpXmlParser.ParseServiceGroup(DbnSmpXmlParser.Load(content));

        logger.LogInformation("SMP ServiceGroup fetched from {SmpUri} with {ServiceReferenceCount} service reference(s)",
            smpBaseUri, serviceGroup.ServiceReferences.Count);
        return serviceGroup;
    }

    public async Task<DbnServiceMetadata> GetServiceMetadataAsync(
        Uri smpBaseUri,
        DbnIdentifier participantIdentifier,
        DbnIdentifier documentTypeIdentifier,
        CancellationToken cancellationToken)
    {
        var content = await GetAsync(BuildServiceMetadataUri(smpBaseUri, participantIdentifier, documentTypeIdentifier),
            DbnDiscoveryFailureKind.ServiceNotSupported, "The SMP has no metadata for the requested document type.", cancellationToken);

        return DbnSmpXmlParser.ParseServiceMetadata(DbnSmpXmlParser.Load(content), timeProvider.GetUtcNow());
    }

    /// <summary>"./bdxr-smp-2/[{scheme}::]{participant id}" with the identifier as one percent-encoded path segment (§3.3).</summary>
    internal static Uri BuildServiceGroupUri(Uri smpBaseUri, DbnIdentifier participantIdentifier) =>
        new(smpBaseUri.AbsoluteUri + "bdxr-smp-2/" + Uri.EscapeDataString(participantIdentifier.ToString()), UriKind.Absolute);

    /// <summary>".../services/[{scheme}::]{service id}" with the service identifier as one percent-encoded path segment.</summary>
    internal static Uri BuildServiceMetadataUri(Uri smpBaseUri, DbnIdentifier participantIdentifier, DbnIdentifier documentTypeIdentifier) =>
        new(BuildServiceGroupUri(smpBaseUri, participantIdentifier).AbsoluteUri + "/services/" + Uri.EscapeDataString(documentTypeIdentifier.ToString()),
            UriKind.Absolute);

    private async Task<byte[]> GetAsync(Uri uri, DbnDiscoveryFailureKind notFoundKind, string notFoundMessage, CancellationToken cancellationToken)
    {
        // One deadline for headers and body: HttpClient.Timeout alone does not cover reading a ResponseHeadersRead body.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(_options.SmpTimeoutSeconds), timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("application/xml");
            request.Headers.Accept.ParseAdd("text/xml");

            using var response = await httpClientFactory.CreateClient(HttpClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                // Host only: the path contains the participant identifier.
                logger.LogDebug("SMP {SmpHost} returned HTTP {StatusCode}", uri.Host, (int)response.StatusCode);
                throw ClassifyStatus(response.StatusCode, notFoundKind, notFoundMessage);
            }

            return await ReadBoundedAsync(response.Content, linked.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (DbnDiscoveryException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException)
        {
            throw new DbnDiscoveryException(DbnDiscoveryFailureKind.SmpUnavailable, "The SMP could not be reached.", exception);
        }
    }

    private static DbnDiscoveryException ClassifyStatus(HttpStatusCode status, DbnDiscoveryFailureKind notFoundKind, string notFoundMessage) =>
        (int)status switch
        {
            404 => new DbnDiscoveryException(notFoundKind, notFoundMessage),
            408 or 429 or >= 500 => new DbnDiscoveryException(DbnDiscoveryFailureKind.SmpUnavailable, "The SMP is temporarily unavailable."),
            >= 300 and < 400 => new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmpResponse, "The SMP attempted an HTTP redirect, which DBN does not allow."),
            _ => new DbnDiscoveryException(DbnDiscoveryFailureKind.InvalidSmpResponse, "The SMP returned an unexpected HTTP response.")
        };

    private async Task<byte[]> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var limit = _options.MaxSmpResponseBytes;
        if (content.Headers.ContentLength > limit)
        {
            throw TooLarge();
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                throw TooLarge();
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();

        static DbnDiscoveryException TooLarge() =>
            new(DbnDiscoveryFailureKind.InvalidSmpResponse, "The SMP response exceeds the configured size limit.");
    }
}
