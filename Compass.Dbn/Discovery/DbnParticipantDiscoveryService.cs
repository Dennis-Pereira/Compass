using System.Text.RegularExpressions;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Discovery.Sml;
using Compass.Dbn.Discovery.Smp;
using Compass.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Compass.Dbn.Discovery;

public sealed partial class DbnParticipantDiscoveryService(
    IDbnSmlResolver smlResolver,
    IDbnSmpClient smpClient,
    TimeProvider timeProvider,
    ILogger<DbnParticipantDiscoveryService> logger) : IDbnParticipantDiscoveryService
{
    public async Task<DbnDiscoveryResult> DiscoverAsync(DbnDiscoveryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            Validate(request);

            var participant = request.ParticipantIdentifier;
            var documentType = request.DocumentTypeIdentifier;

            var smpUri = await smlResolver.ResolveSmpUriAsync(participant, request.Environment, cancellationToken);

            // SMP Profile v1.0 §4.2: ServiceGroup first; never probe ServiceMetadata by trial and error.
            var serviceGroup = await smpClient.GetServiceGroupAsync(smpUri, participant, cancellationToken);
            if (!DbnIdentifierComparer.Matches(serviceGroup.ParticipantIdentifier, participant))
            {
                throw Invalid("The SMP ServiceGroup is for a different participant.");
            }

            // The ServiceMetadata resource is requested exactly as the receiver advertises it (identifiers match case-insensitively).
            var serviceReference = serviceGroup.ServiceReferences.FirstOrDefault(reference => DbnIdentifierComparer.Matches(reference, documentType))
                ?? throw new DbnDiscoveryException(DbnDiscoveryFailureKind.ServiceNotSupported, "The receiver does not support the requested document type.");

            var metadata = await smpClient.GetServiceMetadataAsync(smpUri, participant, serviceReference, cancellationToken);
            var processGroup = SelectProcessGroup(metadata, request);

            // SMP Profile v1.0 §6: follow a Redirect element at most once; a second redirect aborts discovery.
            Uri? redirectedSmpUri = null;
            if (processGroup.RedirectPublisherUri is { } publisherUri)
            {
                if (!DbnUriValidator.TryCreateSmpBaseUri(publisherUri, out var target))
                {
                    throw Invalid("The SMP redirect target is not a valid SMP URL.");
                }

                logger.LogInformation("SMP {SmpUri} redirected ServiceMetadata to {RedirectedSmpUri}", smpUri, target);
                redirectedSmpUri = target;

                metadata = await smpClient.GetServiceMetadataAsync(target, participant, serviceReference, cancellationToken);
                processGroup = SelectProcessGroup(metadata, request);
                if (processGroup.RedirectPublisherUri is not null)
                {
                    throw Invalid("The SMP redirected more than once.");
                }
            }

            logger.LogInformation(
                "SMP ServiceMetadata selected for document type {DocumentType}, process {Process}, transport {TransportProfile}",
                documentType.ToString(), request.ProcessIdentifier.ToString(), DbnProtocolIdentifiers.As4TransportProfile);

            var selected = DbnEndpointSelector.Select(processGroup, timeProvider.GetUtcNow());

            logger.LogInformation(
                "DBN AS4 endpoint resolved: {As4Endpoint} with certificate(s) {CertificateThumbprints}; SMP signature valid, DBN CA trust not validated",
                selected.Address, selected.Certificates.Select(c => $"{c.TypeCode}:{c.Certificate.Sha256Thumbprint}").ToList());

            return new DbnDiscoveryResult(
                participant,
                smpUri,
                redirectedSmpUri,
                documentType,
                request.ProcessIdentifier,
                selected.Endpoint.TransportProfile,
                selected.Address,
                selected.Certificates,
                selected.EncryptionCertificate,
                selected.SigningCertificate,
                metadata.SigningCertificate)
            {
                // Reaching this point means DbnSmpSignatureVerifier accepted the ServiceMetadata signature.
                SmpSignatureCryptographicallyValid = true,

                // Never true until the DBNAlliance CA trust anchors exist; see DbnDiscoveryResult.SmpSignerChainTrusted.
                SmpSignerChainTrusted = false
            };
        }
        catch (DbnDiscoveryException exception)
        {
            // Inner exceptions carry technical detail (DNS/HTTP/XML); identifier values are never part of these messages.
            logger.LogWarning(exception.InnerException,
                "DBN discovery failed in {Environment}: {FailureKind} (retryable: {IsRetryable}). {Reason}",
                request.Environment, exception.Kind, exception.IsRetryable, exception.SafeMessage);
            throw;
        }
    }

    private static DbnProcessMetadata SelectProcessGroup(DbnServiceMetadata metadata, DbnDiscoveryRequest request)
    {
        if (!DbnIdentifierComparer.Matches(metadata.ParticipantIdentifier, request.ParticipantIdentifier))
        {
            throw Invalid("The SMP ServiceMetadata is for a different participant.");
        }

        if (!DbnIdentifierComparer.Matches(metadata.DocumentTypeIdentifier, request.DocumentTypeIdentifier))
        {
            throw Invalid("The SMP ServiceMetadata is for a different document type.");
        }

        var groups = metadata.ProcessMetadata
            .Where(group => group.Processes.Any(process => DbnIdentifierComparer.Matches(process, request.ProcessIdentifier)))
            .ToList();

        return groups.Count switch
        {
            0 => throw new DbnDiscoveryException(DbnDiscoveryFailureKind.ProcessNotSupported, "The receiver does not support the requested process for this document type."),
            1 => groups[0],
            _ => throw Invalid("The SMP ServiceMetadata lists the requested process more than once.")
        };
    }

    /// <summary>
    /// DBN Policy for Using Identifiers v1.2.1: participants need a scheme and an alphanumeric value (§4.2), document types
    /// need a scheme (SMP Profile §5.2), and processes MUST NOT carry a scheme (§5.4). Values are not rewritten.
    /// </summary>
    private static void Validate(DbnDiscoveryRequest request)
    {
        if (request.Environment is not (CompassEnvironment.Test or CompassEnvironment.Production))
        {
            throw InvalidIdentifier("The DBN environment is not supported.");
        }

        var participant = request.ParticipantIdentifier;
        if (participant?.Scheme is null || !SchemePattern().IsMatch(participant.Scheme) || !AlphanumericPattern().IsMatch(participant.Value))
        {
            throw InvalidIdentifier("The participant identifier must have a valid scheme and an alphanumeric value.");
        }

        if (request.DocumentTypeIdentifier?.Scheme is null || request.DocumentTypeIdentifier.Value.Length == 0)
        {
            throw InvalidIdentifier("The document type identifier must have a scheme and a value.");
        }

        if (request.ProcessIdentifier is null || request.ProcessIdentifier.Scheme is not null || request.ProcessIdentifier.Value.Length == 0)
        {
            throw InvalidIdentifier("The process identifier must have a value and no scheme.");
        }
    }

    private static DbnDiscoveryException Invalid(string message) => new(DbnDiscoveryFailureKind.InvalidSmpResponse, message);

    private static DbnDiscoveryException InvalidIdentifier(string message) => new(DbnDiscoveryFailureKind.InvalidIdentifier, message);

    // Scheme identifiers such as GLN, DUNS, US:EIN.
    [GeneratedRegex("^[A-Za-z0-9]+(:[A-Za-z0-9]+)*$")]
    private static partial Regex SchemePattern();

    [GeneratedRegex("^[A-Za-z0-9]+$")]
    private static partial Regex AlphanumericPattern();
}
