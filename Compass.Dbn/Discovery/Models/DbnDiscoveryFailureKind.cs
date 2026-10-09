namespace Compass.Dbn.Discovery.Models;

public enum DbnDiscoveryFailureKind
{
    InvalidIdentifier,
    ParticipantNotRegistered,
    DnsTechnicalFailure,
    InvalidSmlResponse,
    SmpUnavailable,
    InvalidSmpResponse,
    ServiceNotSupported,
    ProcessNotSupported,
    EndpointNotFound,
    CertificateInvalid
}
