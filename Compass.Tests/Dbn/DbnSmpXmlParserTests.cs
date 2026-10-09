using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Discovery.Smp;

namespace Compass.Tests.Dbn;

public class DbnSmpXmlParserTests
{
    private static DbnServiceGroup ParseGroup(string xml) => DbnSmpXmlParser.ParseServiceGroup(DbnSmpXmlParser.Load(DbnTestData.Utf8(xml)));

    private static DbnServiceMetadata ParseMetadata(byte[] content) =>
        DbnSmpXmlParser.ParseServiceMetadata(DbnSmpXmlParser.Load(content), DbnTestData.Now);

    private static void AssertInvalid(Action action)
    {
        var failure = Assert.Throws<DbnDiscoveryException>(action);
        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, failure.Kind);
        Assert.False(failure.IsRetryable);
    }

    // ---- ServiceGroup ----

    [Fact]
    public void ServiceGroup_Valid_IsParsed()
    {
        var group = ParseGroup(DbnTestData.ServiceGroupXml(documentTypes: [DbnTestData.CoreInvoice, "urn:x::Order##dbnalliance-1.0-data-core"]));

        Assert.Equal(new DbnIdentifier("DUNS", "116902221"), group.ParticipantIdentifier);
        Assert.Equal(2, group.ServiceReferences.Count);
        Assert.Equal("bdx-docid-qns", group.ServiceReferences[0].Scheme);
    }

    [Fact]
    public void ServiceGroup_WithoutReferences_IsValid()
    {
        var xml = DbnTestData.ServiceGroupXml().Replace(
            "<sma:ServiceReference><smb:ID schemeID=\"bdx-docid-qns\">" + DbnTestData.CoreInvoice + "</smb:ID></sma:ServiceReference>", "");

        Assert.Empty(ParseGroup(xml).ServiceReferences);
    }

    [Fact]
    public void ServiceGroup_WrongNamespace_IsRejected()
    {
        AssertInvalid(() => ParseGroup(DbnTestData.ServiceGroupXml().Replace("SMP/2/ServiceGroup", "SMP/1/ServiceGroup")));
    }

    [Fact]
    public void ServiceGroup_WrongVersion_IsRejected()
    {
        AssertInvalid(() => ParseGroup(DbnTestData.ServiceGroupXml().Replace(">2.0<", ">1.0<")));
    }

    [Fact]
    public void ServiceGroup_ParticipantWithoutScheme_IsRejected()
    {
        AssertInvalid(() => ParseGroup(DbnTestData.ServiceGroupXml().Replace(" schemeID=\"DUNS\"", "")));
    }

    [Fact]
    public void MalformedXml_IsRejected()
    {
        AssertInvalid(() => DbnSmpXmlParser.Load(DbnTestData.Utf8("<ServiceGroup>")));
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE ServiceGroup [<!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\">]><ServiceGroup>&xxe;</ServiceGroup>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY lol \"lol\"><!ENTITY lol2 \"&lol;&lol;&lol;\">]><ServiceGroup>&lol2;</ServiceGroup>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE ServiceGroup SYSTEM \"https://evil.example.com/x.dtd\"><ServiceGroup/>")]
    public void Dtd_IsRejected(string xml)
    {
        AssertInvalid(() => DbnSmpXmlParser.Load(DbnTestData.Utf8(xml)));
    }

    // ---- ServiceMetadata ----

    [Fact]
    public void ServiceMetadata_Valid_IsParsed()
    {
        var metadata = ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml(
            DbnTestData.ProcessMetadataXml(DbnTestData.EndpointXml(activation: "2026-01-01-09:00"), "bdx:noprocess", "dbnalliance-process-invoicing-1.0"))));

        Assert.Equal(DbnTestData.Document, metadata.DocumentTypeIdentifier);
        Assert.Equal(DbnTestData.Participant, metadata.ParticipantIdentifier);

        var group = Assert.Single(metadata.ProcessMetadata);
        Assert.Equal(["bdx:noprocess", "dbnalliance-process-invoicing-1.0"], group.Processes.Select(p => p.Value));
        Assert.All(group.Processes, p => Assert.Null(p.Scheme));

        var endpoint = Assert.Single(group.Endpoints);
        Assert.Equal(DbnTestData.As4Profile, endpoint.TransportProfile);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(-9)), endpoint.ActivationDate);
        Assert.Null(endpoint.ExpirationDate);
        Assert.Equal("bdxr-as4-signing-encryption", Assert.Single(endpoint.Certificates).TypeCode);
    }

    [Fact]
    public void ServiceMetadata_Redirect_IsParsed()
    {
        var metadata = ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml(
            DbnTestData.ProcessMetadataXml(DbnTestData.RedirectXml("https://other-smp.example.com/")))));

        var group = Assert.Single(metadata.ProcessMetadata);
        Assert.Equal("https://other-smp.example.com/", group.RedirectPublisherUri);
        Assert.Empty(group.Endpoints);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ServiceMetadata_BothOrNeitherRedirectAndEndpoint_IsRejected(bool both)
    {
        var inner = both ? DbnTestData.EndpointXml() + DbnTestData.RedirectXml("https://other.example.com/") : "";

        AssertInvalid(() => ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml(DbnTestData.ProcessMetadataXml(inner)))));
    }

    [Fact]
    public void ServiceMetadata_WrongNamespace_IsRejected()
    {
        AssertInvalid(() => ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml().Replace("SMP/2/ServiceMetadata", "SMP/1/ServiceMetadata"))));
    }

    [Fact]
    public void ServiceMetadata_WithoutProcessMetadata_IsRejected()
    {
        AssertInvalid(() => ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml(processMetadata: ""))));
    }

    [Fact]
    public void ServiceMetadata_InvalidDate_IsRejected()
    {
        AssertInvalid(() => ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml(
            DbnTestData.ProcessMetadataXml(DbnTestData.EndpointXml(activation: "09/10/2026"))))));
    }

    // ---- ServiceMetadata signature (SMP Profile v1.0 §7) ----

    [Fact]
    public void Signature_Missing_IsRejected()
    {
        AssertInvalid(() => ParseMetadata(DbnTestData.Utf8(DbnTestData.ServiceMetadataXml())));
    }

    [Fact]
    public void Signature_TamperedContent_IsRejected()
    {
        var signed = System.Text.Encoding.UTF8.GetString(DbnTestData.Sign(DbnTestData.ServiceMetadataXml()));

        AssertInvalid(() => ParseMetadata(DbnTestData.Utf8(signed.Replace("https://ap.example.com/as4", "https://evil.example.com/as4"))));
    }

    [Fact]
    public void Signature_ReferencingPartOfTheDocument_IsRejected()
    {
        var signed = System.Text.Encoding.UTF8.GetString(DbnTestData.Sign(DbnTestData.ServiceMetadataXml()));

        AssertInvalid(() => ParseMetadata(DbnTestData.Utf8(signed.Replace("URI=\"\"", "URI=\"#part\""))));
    }

    [Fact]
    public void Signature_WithCanonicalization10_IsRejected()
    {
        AssertInvalid(() => ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml(), canonicalization: "http://www.w3.org/TR/2001/REC-xml-c14n-20010315")));
    }

    [Fact]
    public void Signature_Twice_IsRejected()
    {
        var signed = System.Text.Encoding.UTF8.GetString(DbnTestData.Sign(DbnTestData.ServiceMetadataXml()));
        var signature = signed[signed.IndexOf("<Signature", StringComparison.Ordinal)..signed.LastIndexOf("</ServiceMetadata>", StringComparison.Ordinal)];

        AssertInvalid(() => ParseMetadata(DbnTestData.Utf8(signed.Replace("</ServiceMetadata>", signature + "</ServiceMetadata>"))));
    }

    [Theory]
    [InlineData("http://www.w3.org/2001/10/xml-exc-c14n#")]
    [InlineData("http://www.w3.org/2006/12/xml-c14n11#WithComments")]
    public void Signature_WithOtherDeclaredCanonicalization_IsRejected(string algorithm)
    {
        var signed = System.Text.Encoding.UTF8.GetString(DbnTestData.Sign(DbnTestData.ServiceMetadataXml()));

        AssertInvalid(() => ParseMetadata(DbnTestData.Utf8(signed.Replace("http://www.w3.org/2006/12/xml-c14n11", algorithm))));
    }

    // ---- C14N 1.1: never a silent C14N 1.0 substitute ----

    [Fact]
    public void C14n11Identifier_MapsToGuardedTransform_AndC14n10IsUnchanged()
    {
        DbnSmpSignatureVerifier.EnsureInitialized();

        // Resolved the same way SignedXml resolves SignedInfo/CanonicalizationMethod during verification.
        var c14n11 = Assert.IsType<DbnCanonicalization11Transform>(
            new System.Security.Cryptography.Xml.SignedInfo { CanonicalizationMethod = "http://www.w3.org/2006/12/xml-c14n11" }.CanonicalizationMethodObject);
        Assert.Equal("http://www.w3.org/2006/12/xml-c14n11", c14n11.Algorithm);

        var c14n10 = new System.Security.Cryptography.Xml.SignedInfo { CanonicalizationMethod = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315" }
            .CanonicalizationMethodObject;
        Assert.IsType<System.Security.Cryptography.Xml.XmlDsigC14NTransform>(c14n10);
        Assert.Equal("http://www.w3.org/TR/2001/REC-xml-c14n-20010315", c14n10.Algorithm);
    }

    [Theory]
    [InlineData("xml:base=\"https://example.com/\"")]
    [InlineData("xml:id=\"x1\"")]
    [InlineData("xml:lang=\"en\"")]
    [InlineData("xml:space=\"preserve\"")]
    public void C14n11Transform_FailsClosed_OnXmlNamespaceAttributes(string attribute)
    {
        var document = new System.Xml.XmlDocument { PreserveWhitespace = true };
        document.LoadXml($"<a><b {attribute}><c>text</c></b></a>");

        Assert.Throws<System.Security.Cryptography.CryptographicException>(() => new DbnCanonicalization11Transform().LoadInput(document));
    }

    [Fact]
    public void C14n11Transform_WithoutXmlNamespaceAttributes_ProducesCanonicalOctets()
    {
        // In this input class W3C C14N 1.1 §2.4 has no effect, so the 1.1 octets are those of the common canonical form.
        const string xml = "<a xmlns=\"urn:a\" xmlns:p=\"urn:p\" z=\"2\" b=\"1\"><p:b p:k=\"v\">t &amp; &lt;</p:b><e/></a>";
        var document = new System.Xml.XmlDocument { PreserveWhitespace = true };
        document.LoadXml(xml);

        var transform = new DbnCanonicalization11Transform();
        transform.LoadInput(document);
        var octets = new StreamReader((Stream)transform.GetOutput()).ReadToEnd();

        Assert.Equal("<a xmlns=\"urn:a\" xmlns:p=\"urn:p\" b=\"1\" z=\"2\"><p:b p:k=\"v\">t &amp; &lt;</p:b><e></e></a>", octets);
    }

    [Theory]
    [InlineData("xml:base=\"https://example.com/\"")]
    [InlineData("xml:id=\"root\"")]
    [InlineData("xml:lang=\"en\"")]
    public void Signature_WithXmlAttributeOnSignedInfoAncestor_FailsClosed(string attribute)
    {
        // The guarded transform refuses to even create such a signature (.NET propagates ancestor xml:* into SignedInfo).
        var unsignable = DbnTestData.ServiceMetadataXml().Replace("<ServiceMetadata ", $"<ServiceMetadata {attribute} ");
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() => DbnTestData.Sign(unsignable));

        // A received document with such an attribute is refused before any C14N 1.0 based computation runs.
        var signed = System.Text.Encoding.UTF8.GetString(DbnTestData.Sign(DbnTestData.ServiceMetadataXml()))
            .Replace("<ServiceMetadata ", $"<ServiceMetadata {attribute} ");

        var failure = Assert.Throws<DbnDiscoveryException>(() => ParseMetadata(DbnTestData.Utf8(signed)));

        Assert.Equal(DbnDiscoveryFailureKind.InvalidSmpResponse, failure.Kind);
        Assert.Contains("C14N 1.1", failure.SafeMessage);
    }

    [Fact]
    public void Signature_WithXmlLangOutsideSignedInfoAncestors_Verifies()
    {
        // The Reference node-set is converted with C14N 1.0 by XML-DSig definition, so body xml:lang is unaffected.
        var xml = DbnTestData.ServiceMetadataXml().Replace("<smb:Contact>", "<smb:Contact xml:lang=\"en\">");

        Assert.Single(ParseMetadata(DbnTestData.Sign(xml)).ProcessMetadata);
    }

    [Fact]
    public void Signature_ByExpiredCertificate_IsRejected()
    {
        var expired = DbnTestData.CreateCertificate("Expired SMP", DbnTestData.Now.AddYears(-2), DbnTestData.Now.AddDays(-1));

        AssertInvalid(() => ParseMetadata(DbnTestData.Sign(DbnTestData.ServiceMetadataXml(), expired)));
    }

    [Theory]
    [InlineData("2026-10-09", 2026, 10, 9, 0)]
    [InlineData("2026-10-09Z", 2026, 10, 9, 0)]
    [InlineData("2026-08-10-09:00", 2026, 8, 10, -9)]
    [InlineData("2026-08-10+05:30", 2026, 8, 10, 5.5)]
    public void XsdDate_IsParsedWithTimeZone(string text, int year, int month, int day, double offsetHours)
    {
        Assert.Equal(new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.FromHours(offsetHours)), DbnSmpXmlParser.ParseXsdDate(text));
    }
}
