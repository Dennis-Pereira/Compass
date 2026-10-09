using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Tests.Api;
using static Compass.Tests.Dbn.DbnTestData;

namespace Compass.Tests.Dbn;

/// <summary>SML → ServiceGroup → ServiceMetadata → endpoint, composed over fake DNS and fake HTTP (no internet).</summary>
public class DbnParticipantDiscoveryServiceTests
{
    private static (DbnParticipantDiscoveryService Service, FakeDnsNaptrClient Dns, FakeSmpHandler Http, CapturingLoggerProvider Logs) Arrange(
        string? serviceMetadataXml = null,
        string? serviceGroupXml = null)
    {
        var discovery = CreateDiscovery();
        discovery.Http
            .Serve(ServiceGroupUri(), Utf8(serviceGroupXml ?? ServiceGroupXml()))
            .Serve(ServiceMetadataUri(), Sign(serviceMetadataXml ?? ServiceMetadataXml()));
        return discovery;
    }

    private static string WithEndpoints(params string[] endpoints) =>
        ServiceMetadataXml(ProcessMetadataXml(string.Concat(endpoints)));

    private static async Task<DbnDiscoveryException> FailsAsync(DbnParticipantDiscoveryService service, DbnDiscoveryRequest? request = null) =>
        await Assert.ThrowsAsync<DbnDiscoveryException>(() => service.DiscoverAsync(request ?? Request(), default));

    [Fact]
    public async Task Discover_ResolvesEndpointAndCertificate()
    {
        var (service, dns, http, _) = Arrange();

        var result = await service.DiscoverAsync(Request(), default);

        Assert.Equal("bpjgzdaccnhfykzixxryrciwxecljmusahfszhijcuzsssasefwa.sml.dbnalliance.com", Assert.Single(dns.QueriedNames));
        Assert.Equal(SmpBase, result.SmpUri.AbsoluteUri);
        Assert.Null(result.RedirectedSmpUri);
        Assert.Equal(Participant, result.ParticipantIdentifier);
        Assert.Equal(Document, result.DocumentTypeIdentifier);
        Assert.Equal(NoProcess, result.ProcessIdentifier);
        Assert.Equal(As4Profile, result.TransportProfile);
        Assert.Equal("https://ap.example.com/as4", result.As4Endpoint.AbsoluteUri);

        var certificate = Assert.Single(result.EndpointCertificates);
        Assert.Equal("bdxr-as4-signing-encryption", certificate.TypeCode);
        Assert.Same(certificate, result.EncryptionCertificate);
        Assert.Same(certificate, result.SigningCertificate);
        Assert.True(result.SmpSignatureCryptographicallyValid);
        Assert.False(result.SmpSignerChainTrusted);
        Assert.Equal(ApCertificate.RawData, certificate.Certificate.Der);
        Assert.Equal("CN=AP", certificate.Certificate.Subject);
        Assert.Equal(64, certificate.Certificate.Sha256Thumbprint.Length);
        Assert.Equal("CN=SMP Signer", result.SmpSigningCertificate.Subject);

        // ServiceGroup first, then ServiceMetadata; GET only.
        Assert.Equal([ServiceGroupUri().AbsoluteUri, ServiceMetadataUri().AbsoluteUri], http.Requests.Select(r => r.RequestUri!.AbsoluteUri));
        Assert.All(http.Requests, r => Assert.Equal(HttpMethod.Get, r.Method));
    }

    [Fact]
    public async Task Discover_MatchesDocumentAndProcessCaseInsensitively()
    {
        var (service, _, http, _) = Arrange();

        var result = await service.DiscoverAsync(Request(
            document: new DbnIdentifier("BDX-DOCID-QNS", CoreInvoice.ToUpperInvariant()),
            process: new DbnIdentifier(null, "BDX:NOPROCESS")), default);

        Assert.Equal(As4Profile, result.TransportProfile);

        // The ServiceMetadata resource is requested with the receiver's advertised casing.
        Assert.Equal(ServiceMetadataUri().AbsoluteUri, http.Requests[1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Discover_LogsNoParticipantValue()
    {
        var (service, _, _, logs) = Arrange();

        await service.DiscoverAsync(Request(), default);

        var text = string.Join("\n", logs.Entries.Select(e => e.Message + " " + string.Join(" ", e.Properties.Values)));
        Assert.DoesNotContain("116902221", text);
        Assert.DoesNotContain(ApCertificateBase64[..40], text);
        Assert.Contains(logs.Entries, e => e.Message.Contains("DBN AS4 endpoint resolved"));
    }

    [Theory]
    [InlineData("DUNS", "116-902-221", null, "bdx:noprocess")]
    [InlineData(null, "116902221", null, "bdx:noprocess")]
    [InlineData("DUNS", "", null, "bdx:noprocess")]
    [InlineData("DU NS", "116902221", null, "bdx:noprocess")]
    [InlineData("DUNS", "116902221", "scheme", "bdx:noprocess")]
    [InlineData("DUNS", "116902221", null, "")]
    public async Task Discover_InvalidIdentifiers_FailWithoutNetwork(string? scheme, string value, string? processScheme, string process)
    {
        var (service, dns, http, _) = Arrange();

        var failure = await FailsAsync(service, Request(participant: new DbnIdentifier(scheme, value), process: new DbnIdentifier(processScheme, process)));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidIdentifier, failure.Kind);
        Assert.Empty(dns.QueriedNames);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Discover_DocumentTypeWithoutScheme_IsInvalidIdentifier()
    {
        var (service, _, _, _) = Arrange();

        Assert.Equal(DbnDiscoveryFailureKind.InvalidIdentifier,
            (await FailsAsync(service, Request(document: new DbnIdentifier(null, CoreInvoice)))).Kind);
    }

    [Fact]
    public async Task Discover_DocumentNotInServiceGroup_IsServiceNotSupported_WithoutFetchingMetadata()
    {
        var (service, _, http, _) = Arrange(serviceGroupXml: ServiceGroupXml(documentTypes: "urn:x::Order##dbnalliance-1.0-data-core"));

        var failure = await FailsAsync(service);

        Assert.Equal(DbnDiscoveryFailureKind.ServiceNotSupported, failure.Kind);
        Assert.False(failure.IsRetryable);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Discover_ServiceGroupForAnotherParticipant_IsInvalid()
    {
        var (service, _, _, _) = Arrange(serviceGroupXml: ServiceGroupXml(participantValue: "999999999"));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, (await FailsAsync(service)).Kind);
    }

    [Fact]
    public async Task Discover_MetadataForAnotherParticipant_IsInvalid()
    {
        var (service, _, _, _) = Arrange(ServiceMetadataXml(participantValue: "999999999"));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, (await FailsAsync(service)).Kind);
    }

    [Fact]
    public async Task Discover_MetadataForAnotherDocumentType_IsInvalid()
    {
        var (service, _, _, _) = Arrange(ServiceMetadataXml(documentType: "urn:x::Order##dbnalliance-1.0-data-core"));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, (await FailsAsync(service)).Kind);
    }

    [Fact]
    public async Task Discover_ProcessNotAdvertised_IsProcessNotSupported()
    {
        var (service, _, _, _) = Arrange(ServiceMetadataXml(ProcessMetadataXml(EndpointXml(), "dbnalliance-process-invoicing-1.0")));

        var failure = await FailsAsync(service);

        Assert.Equal(DbnDiscoveryFailureKind.ProcessNotSupported, failure.Kind);
        Assert.False(failure.IsRetryable);
    }

    [Fact]
    public async Task Discover_SelectsTheDbnAs4Endpoint_IgnoringOtherTransports()
    {
        var (service, _, _, _) = Arrange(WithEndpoints(
            EndpointXml("peppol-transport-as4-v2_0", "https://peppol.example.com/as4"),
            EndpointXml("busdox-transport-as2-ver1p0", "https://as2.example.com/"),
            EndpointXml(As4Profile, "https://dbn.example.com/as4")));

        Assert.Equal("https://dbn.example.com/as4", (await service.DiscoverAsync(Request(), default)).As4Endpoint.AbsoluteUri);
    }

    [Fact]
    public async Task Discover_OnlyNonDbnTransports_IsEndpointNotFound()
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml("peppol-transport-as4-v2_0")));

        Assert.Equal(DbnDiscoveryFailureKind.EndpointNotFound, (await FailsAsync(service)).Kind);
    }

    [Fact]
    public async Task Discover_IgnoresNotYetActiveAndExpiredEndpoints()
    {
        var (service, _, _, _) = Arrange(WithEndpoints(
            EndpointXml(address: "https://future.example.com/as4", activation: "2026-12-01Z"),
            EndpointXml(address: "https://expired.example.com/as4", activation: "2025-01-01Z", expiration: "2026-10-09Z"),
            EndpointXml(address: "https://current.example.com/as4", activation: "2026-01-01Z", expiration: "2026-10-10Z")));

        Assert.Equal("https://current.example.com/as4", (await service.DiscoverAsync(Request(), default)).As4Endpoint.AbsoluteUri);
    }

    [Fact]
    public async Task Discover_TwoActiveDbnEndpoints_IsInvalidRatherThanArbitrary()
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(address: "https://a.example.com/as4"), EndpointXml(address: "https://b.example.com/as4")));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, (await FailsAsync(service)).Kind);
    }

    [Theory]
    [InlineData("http://ap.example.com/as4")]
    [InlineData("https://ap.example.com:8443/as4")]
    public async Task Discover_As4AddressAcceptsHttpAndHttps_AsDbnMandatesNoScheme(string address)
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(address: address)));

        Assert.Equal(address, (await service.DiscoverAsync(Request(), default)).As4Endpoint.AbsoluteUri);
    }

    [Theory]
    [InlineData("ftp://ap.example.com/as4")]
    [InlineData("file:///c:/as4")]
    [InlineData("data:text/plain,as4")]
    [InlineData("https://user:secret@ap.example.com/as4")]
    [InlineData("/as4")]
    [InlineData("not a url")]
    public async Task Discover_UnsafeOrMalformedAs4Address_IsInvalid(string address)
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(address: address)));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, (await FailsAsync(service)).Kind);
    }

    // ---- Certificate roles (DBN AS4 §4.2.6 encryption mandatory; BDXR AS4 §2.2.5/§2.2.36/§2.3) ----

    [Fact]
    public async Task Discover_SigningEncryptionCertificate_FillsBothRoles()
    {
        var (service, _, _, _) = Arrange();

        var result = await service.DiscoverAsync(Request(), default);

        Assert.Equal("bdxr-as4-signing-encryption", result.EncryptionCertificate.TypeCode);
        Assert.Same(result.EncryptionCertificate, result.SigningCertificate);
    }

    [Fact]
    public async Task Discover_SeparateSigningAndEncryptionCertificates_FillTheirRoles()
    {
        var signing = Convert.ToBase64String(CreateCertificate("Signing", Now.AddYears(-1), Now.AddYears(1)).RawData);
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates:
            [CertificateXml("bdxr-as4-encryption"), CertificateXml("bdxr-as4-signing", signing)])));

        var result = await service.DiscoverAsync(Request(), default);

        Assert.Equal("bdxr-as4-encryption", result.EncryptionCertificate.TypeCode);
        Assert.Equal("bdxr-as4-signing", result.SigningCertificate.TypeCode);
        Assert.Equal("CN=Signing", result.SigningCertificate.Certificate.Subject);
    }

    [Fact]
    public async Task Discover_SigningOnlyCertificate_FailsClosed_EncryptionIsMandatory()
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates: CertificateXml("bdxr-as4-signing"))));

        var failure = await FailsAsync(service);

        Assert.Equal(DbnDiscoveryFailureKind.CertificateInvalid, failure.Kind);
        Assert.Contains("encryption certificate", failure.SafeMessage);
    }

    [Fact]
    public async Task Discover_EncryptionOnlyCertificate_FailsClosed_ReceiptSigningCertificateIsRequired()
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates: CertificateXml("bdxr-as4-encryption"))));

        var failure = await FailsAsync(service);

        Assert.Equal(DbnDiscoveryFailureKind.CertificateInvalid, failure.Kind);
        Assert.Contains("signing certificate", failure.SafeMessage);
    }

    [Fact]
    public async Task Discover_ExpiredEncryptionCertificate_FailsClosed()
    {
        var signing = Convert.ToBase64String(CreateCertificate("Signing", Now.AddYears(-1), Now.AddYears(1)).RawData);
        var expiredEncryption = Convert.ToBase64String(CreateCertificate("Old encryption", Now.AddYears(-3), Now.AddDays(-1)).RawData);
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates:
        [
            CertificateXml("bdxr-as4-encryption", expiredEncryption),
            CertificateXml("bdxr-as4-signing", signing)
        ])));

        var failure = await FailsAsync(service);

        Assert.Equal(DbnDiscoveryFailureKind.CertificateInvalid, failure.Kind);
        Assert.Contains("encryption certificate", failure.SafeMessage);
    }

    [Fact]
    public async Task Discover_TwoEncryptionCapableCertificates_IsAmbiguous()
    {
        var other = Convert.ToBase64String(CreateCertificate("Encryption", Now.AddYears(-1), Now.AddYears(1)).RawData);
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates:
            [CertificateXml("bdxr-as4-signing-encryption"), CertificateXml("bdxr-as4-encryption", other)])));

        var failure = await FailsAsync(service);

        Assert.Equal(DbnDiscoveryFailureKind.CertificateInvalid, failure.Kind);
        Assert.Contains("more than one valid encryption certificate", failure.SafeMessage);
    }

    // ---- SMP signer trust (DBN SMP Profile §7) ----

    [Fact]
    public async Task Discover_ReportsValidSignature_ButNeverATrustedSignerChain()
    {
        var (service, _, _, logs) = Arrange();

        var result = await service.DiscoverAsync(Request(), default);

        Assert.True(result.SmpSignatureCryptographicallyValid);
        Assert.False(result.SmpSignerChainTrusted);
        Assert.Contains(logs.Entries, e => e.Message.Contains("DBN CA trust not validated"));
    }

    [Fact]
    public async Task Discover_ReturnsAllValidCertificatesByTypeCode()
    {
        var signing = Convert.ToBase64String(CreateCertificate("Signing", Now.AddYears(-1), Now.AddYears(1)).RawData);
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates:
        [
            CertificateXml("bdxr-as4-encryption"),
            CertificateXml("bdxr-as4-signing", signing),
            CertificateXml("vendor-specific-code")
        ])));

        var result = await service.DiscoverAsync(Request(), default);

        Assert.Equal(["bdxr-as4-encryption", "bdxr-as4-signing"], result.EndpointCertificates.Select(c => c.TypeCode));
    }

    [Fact]
    public async Task Discover_IgnoresCertificatesOutsideTheirSmpPeriod()
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates:
        [
            CertificateXml(activation: "2026-11-01Z", expiration: "2027-11-01Z"),
            CertificateXml(activation: "2025-01-01Z", expiration: "2026-10-09Z"),
            CertificateXml(activation: "2026-10-09Z", expiration: "2026-10-10Z")
        ])));

        var certificate = Assert.Single((await service.DiscoverAsync(Request(), default)).EndpointCertificates);
        Assert.Equal(new DateTimeOffset(2026, 10, 9, 0, 0, 0, TimeSpan.Zero), certificate.ActivationDate);
    }

    [Theory]
    [InlineData("not-base64!!", "application/base64")]
    [InlineData("SGVsbG8gd29ybGQ=", "application/base64")]
    [InlineData(null, "application/x-pem-file")]
    public async Task Discover_EndpointWithoutValidCertificate_IsCertificateInvalid(string? base64, string mimeCode)
    {
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates: CertificateXml(base64: base64, mimeCode: mimeCode))));

        var failure = await FailsAsync(service);

        Assert.Equal(DbnDiscoveryFailureKind.CertificateInvalid, failure.Kind);
        Assert.False(failure.IsRetryable);
    }

    [Fact]
    public async Task Discover_ExpiredX509Certificate_IsCertificateInvalid()
    {
        var expired = Convert.ToBase64String(CreateCertificate("Old AP", Now.AddYears(-3), Now.AddDays(-1)).RawData);
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates: CertificateXml(base64: expired))));

        Assert.Equal(DbnDiscoveryFailureKind.CertificateInvalid, (await FailsAsync(service)).Kind);
    }

    [Fact]
    public async Task Discover_TwoValidCertificatesWithSameTypeCode_IsCertificateInvalid()
    {
        var other = Convert.ToBase64String(CreateCertificate("Other AP", Now.AddYears(-1), Now.AddYears(1)).RawData);
        var (service, _, _, _) = Arrange(WithEndpoints(EndpointXml(certificates: [CertificateXml(), CertificateXml(base64: other)])));

        Assert.Equal(DbnDiscoveryFailureKind.CertificateInvalid, (await FailsAsync(service)).Kind);
    }

    [Fact]
    public async Task Discover_FollowsOneMetadataRedirect()
    {
        const string target = "https://redirected-smp.example.com/";
        var (service, _, http, _) = Arrange(ServiceMetadataXml(ProcessMetadataXml(RedirectXml(target))));
        http.Serve(ServiceMetadataUri(target), Sign(ServiceMetadataXml()));

        var result = await service.DiscoverAsync(Request(), default);

        Assert.Equal(target, result.RedirectedSmpUri?.AbsoluteUri);
        Assert.Equal(SmpBase, result.SmpUri.AbsoluteUri);
        Assert.Equal(3, http.Requests.Count);
        Assert.Equal(ServiceMetadataUri(target).AbsoluteUri, http.Requests[2].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Discover_SecondRedirect_IsInvalid()
    {
        const string target = "https://redirected-smp.example.com/";
        var (service, _, http, _) = Arrange(ServiceMetadataXml(ProcessMetadataXml(RedirectXml(target))));
        http.Serve(ServiceMetadataUri(target), Sign(ServiceMetadataXml(ProcessMetadataXml(RedirectXml("https://third.example.com/")))));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, (await FailsAsync(service)).Kind);
        Assert.Equal(3, http.Requests.Count);
    }

    [Fact]
    public async Task Discover_UnsafeRedirectTarget_IsInvalid()
    {
        var (service, _, http, _) = Arrange(ServiceMetadataXml(ProcessMetadataXml(RedirectXml("http://insecure.example.com/"))));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, (await FailsAsync(service)).Kind);
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task Discover_ParticipantNotInSml_IsNotRegistered()
    {
        var (service, dns, http, _) = Arrange();
        dns.Records.Clear();

        Assert.Equal(DbnDiscoveryFailureKind.ParticipantNotRegistered, (await FailsAsync(service)).Kind);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Discover_FailureIsLoggedWithKind()
    {
        var (service, dns, _, logs) = Arrange();
        dns.Exception = new TimeoutException("DNS timed out");

        var failure = await FailsAsync(service);

        Assert.True(failure.IsRetryable);
        var log = Assert.Single(logs.Entries, e => e.Message.StartsWith("DBN discovery failed", StringComparison.Ordinal));
        Assert.Equal(DbnDiscoveryFailureKind.DnsTechnicalFailure, log.Properties["FailureKind"]);
        Assert.IsType<TimeoutException>(log.Exception);
    }
}
