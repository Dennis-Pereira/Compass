using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Discovery.Sml;
using Compass.Dbn.Discovery.Smp;
using Compass.Domain.Enums;
using Compass.Tests.Api;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Compass.Tests.Dbn;

/// <summary>Local DBN discovery fixtures: self-signed certificates, SMP XML builders, fake DNS and fake HTTP. No network use.</summary>
internal static class DbnTestData
{
    public static readonly DateTimeOffset Now = new(2026, 10, 9, 12, 0, 0, TimeSpan.Zero);

    public const string SmpBase = "https://smp.example.com/dbna/smp-test/";
    public const string As4Profile = "bdxr-as4-1.0#dbnalliance-1.0";
    public const string CoreInvoice = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##DBNAlliance-1.0-data-Core";

    public static DbnIdentifier Participant => new("DUNS", "116902221");
    public static DbnIdentifier Document => new("bdx-docid-qns", CoreInvoice);
    public static DbnIdentifier NoProcess => new(null, "bdx:noprocess");

    public static DbnDiscoveryRequest Request(DbnIdentifier? participant = null, DbnIdentifier? document = null, DbnIdentifier? process = null) =>
        new(CompassEnvironment.Test, participant ?? Participant, document ?? Document, process ?? NoProcess);

    private static readonly Lazy<X509Certificate2> LazySmpSigner = new(() => CreateCertificate("SMP Signer", Now.AddYears(-1), Now.AddYears(1)));
    private static readonly Lazy<X509Certificate2> LazyApCertificate = new(() => CreateCertificate("AP", Now.AddYears(-1), Now.AddYears(1)));

    public static X509Certificate2 SmpSigner => LazySmpSigner.Value;
    public static X509Certificate2 ApCertificate => LazyApCertificate.Value;
    public static string ApCertificateBase64 => Convert.ToBase64String(ApCertificate.RawData);

    public static X509Certificate2 CreateCertificate(string commonName, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={commonName}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(notBefore, notAfter);
    }

    // ---- XML builders ----

    private const string Namespaces =
        "xmlns:sma=\"http://docs.oasis-open.org/bdxr/ns/SMP/2/AggregateComponents\" xmlns:smb=\"http://docs.oasis-open.org/bdxr/ns/SMP/2/BasicComponents\"";

    public static string ServiceGroupXml(string participantScheme = "DUNS", string participantValue = "116902221", params string[] documentTypes)
    {
        var references = string.Concat((documentTypes.Length == 0 ? [CoreInvoice] : documentTypes)
            .Select(d => $"<sma:ServiceReference><smb:ID schemeID=\"bdx-docid-qns\">{Escape(d)}</smb:ID></sma:ServiceReference>"));

        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
            + $"<ServiceGroup xmlns=\"http://docs.oasis-open.org/bdxr/ns/SMP/2/ServiceGroup\" {Namespaces}>"
            + "<smb:SMPVersionID>2.0</smb:SMPVersionID>"
            + $"<smb:ParticipantID schemeID=\"{participantScheme}\">{participantValue}</smb:ParticipantID>{references}</ServiceGroup>";
    }

    public static string CertificateXml(
        string typeCode = "bdxr-as4-signing-encryption",
        string? base64 = null,
        string activation = "2026-01-01Z",
        string expiration = "2027-01-01Z",
        string mimeCode = "application/base64") =>
        $"<sma:Certificate><smb:TypeCode>{typeCode}</smb:TypeCode><smb:ActivationDate>{activation}</smb:ActivationDate>"
        + $"<smb:ExpirationDate>{expiration}</smb:ExpirationDate>"
        + $"<smb:ContentBinaryObject mimeCode=\"{mimeCode}\">{base64 ?? ApCertificateBase64}</smb:ContentBinaryObject></sma:Certificate>";

    public static string EndpointXml(
        string transportProfile = As4Profile,
        string address = "https://ap.example.com/as4",
        string? activation = null,
        string? expiration = null,
        params string[] certificates) =>
        $"<sma:Endpoint><smb:TransportProfileID>{transportProfile}</smb:TransportProfileID><smb:Contact>ops@example.com</smb:Contact>"
        + $"<smb:AddressURI>{address}</smb:AddressURI>"
        + (activation is null ? "" : $"<smb:ActivationDate>{activation}</smb:ActivationDate>")
        + (expiration is null ? "" : $"<smb:ExpirationDate>{expiration}</smb:ExpirationDate>")
        + string.Concat(certificates.Length == 0 ? [CertificateXml()] : certificates)
        + "</sma:Endpoint>";

    public static string ProcessMetadataXml(string inner, params string[] processes) =>
        "<sma:ProcessMetadata>"
        + string.Concat((processes.Length == 0 ? ["bdx:noprocess"] : processes).Select(p => $"<sma:Process><smb:ID>{p}</smb:ID></sma:Process>"))
        + inner + "</sma:ProcessMetadata>";

    public static string RedirectXml(string publisherUri) => $"<sma:Redirect><smb:PublisherURI>{publisherUri}</smb:PublisherURI></sma:Redirect>";

    public static string ServiceMetadataXml(
        string? processMetadata = null,
        string participantScheme = "DUNS",
        string participantValue = "116902221",
        string documentType = CoreInvoice,
        string version = "2.0") =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
        + $"<ServiceMetadata xmlns=\"http://docs.oasis-open.org/bdxr/ns/SMP/2/ServiceMetadata\" {Namespaces}>"
        + $"<smb:SMPVersionID>{version}</smb:SMPVersionID>"
        + $"<smb:ID schemeID=\"bdx-docid-qns\">{Escape(documentType)}</smb:ID>"
        + $"<smb:ParticipantID schemeID=\"{participantScheme}\">{participantValue}</smb:ParticipantID>"
        + (processMetadata ?? ProcessMetadataXml(EndpointXml()))
        + "</ServiceMetadata>";

    /// <summary>Signs like a DBN SMP: enveloped, Reference URI="", C14N 1.1, RSA-SHA256, X509Data in KeyInfo.</summary>
    public static byte[] Sign(string xml, X509Certificate2? signer = null, string canonicalization = "http://www.w3.org/2006/12/xml-c14n11")
    {
        DbnSmpSignatureVerifier.EnsureInitialized();
        signer ??= SmpSigner;

        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(xml);

        var signedXml = new SignedXml(document) { SigningKey = signer.GetRSAPrivateKey() };
        signedXml.SignedInfo!.CanonicalizationMethod = canonicalization;
        signedXml.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;

        var reference = new Reference(string.Empty) { DigestMethod = SignedXml.XmlDsigSHA256Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        signedXml.AddReference(reference);

        var keyInfo = new KeyInfo();
        keyInfo.AddClause(new KeyInfoX509Data(signer));
        signedXml.KeyInfo = keyInfo;

        signedXml.ComputeSignature();
        document.DocumentElement!.AppendChild(document.ImportNode(signedXml.GetXml(), deep: true));
        return Encoding.UTF8.GetBytes(document.OuterXml);
    }

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static string Escape(string value) => System.Security.SecurityElement.Escape(value);

    // ---- Composition ----

    public static DnsNaptrRecord NaptrRecord(
        string url = SmpBase,
        int order = 100,
        int preference = 10,
        string flags = "U",
        string service = "oasis-bdxr-smp-2#dbnalliance-1.1",
        string? regularExpression = null) =>
        new(order, preference, flags, service, regularExpression ?? $"!^.*$!{url}!", "");

    public static Uri ServiceGroupUri(DbnIdentifier? participant = null, string smpBase = SmpBase) =>
        DbnSmpClient.BuildServiceGroupUri(new Uri(smpBase), participant ?? Participant);

    public static Uri ServiceMetadataUri(string smpBase = SmpBase) =>
        DbnSmpClient.BuildServiceMetadataUri(new Uri(smpBase), Participant, Document);

    public static DbnSmpClient CreateSmpClient(FakeSmpHandler handler, int maxResponseBytes = 1048576, int timeoutSeconds = 15) =>
        new(new FakeHttpClientFactory(handler),
            Options.Create(new DbnDiscoveryOptions { MaxSmpResponseBytes = maxResponseBytes, SmpTimeoutSeconds = timeoutSeconds }),
            new DbnFixedTimeProvider(Now),
            new LoggerFactory().CreateLogger<DbnSmpClient>());

    public static (DbnParticipantDiscoveryService Service, FakeDnsNaptrClient Dns, FakeSmpHandler Http, CapturingLoggerProvider Logs) CreateDiscovery()
    {
        var logs = new CapturingLoggerProvider();
        var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs).SetMinimumLevel(LogLevel.Debug));
        var dns = new FakeDnsNaptrClient { Records = { NaptrRecord() } };
        var http = new FakeSmpHandler();

        var service = new DbnParticipantDiscoveryService(
            new DbnSmlResolver(dns, loggerFactory.CreateLogger<DbnSmlResolver>()),
            new DbnSmpClient(new FakeHttpClientFactory(http), Options.Create(new DbnDiscoveryOptions()), new DbnFixedTimeProvider(Now),
                loggerFactory.CreateLogger<DbnSmpClient>()),
            new DbnFixedTimeProvider(Now),
            loggerFactory.CreateLogger<DbnParticipantDiscoveryService>());

        return (service, dns, http, logs);
    }
}

internal sealed class DbnFixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class FakeDnsNaptrClient : IDnsNaptrClient
{
    public List<DnsNaptrRecord> Records { get; } = [];
    public Exception? Exception { get; set; }
    public List<string> QueriedNames { get; } = [];

    public Task<IReadOnlyList<DnsNaptrRecord>> QueryNaptrAsync(string name, CancellationToken cancellationToken)
    {
        QueriedNames.Add(name);
        return Exception is null ? Task.FromResult<IReadOnlyList<DnsNaptrRecord>>(Records.ToList()) : Task.FromException<IReadOnlyList<DnsNaptrRecord>>(Exception);
    }
}

/// <summary>Serves canned responses by absolute URI and records every request.</summary>
internal sealed class FakeSmpHandler : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpResponseMessage>> _responses = new(StringComparer.Ordinal);

    public List<HttpRequestMessage> Requests { get; } = [];

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? Override { get; set; }

    public FakeSmpHandler Serve(Uri uri, byte[] body, HttpStatusCode status = HttpStatusCode.OK)
    {
        _responses[uri.AbsoluteUri] = () => new HttpResponseMessage(status) { Content = new ByteArrayContent(body) };
        return this;
    }

    public FakeSmpHandler Serve(Uri uri, HttpStatusCode status) => Serve(uri, [], status);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Override is not null)
        {
            return Override(request, cancellationToken);
        }

        return Task.FromResult(_responses.TryGetValue(request.RequestUri!.AbsoluteUri, out var respond)
            ? respond()
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

internal sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}
