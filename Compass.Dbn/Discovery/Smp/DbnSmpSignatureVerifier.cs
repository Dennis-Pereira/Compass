using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Discovery.Smp;

/// <summary>
/// ServiceMetadata signature validation (DBN SMP Profile v1.0 §7, OASIS SMP 2.0 §5.6.2): exactly one enveloped signature,
/// a direct child of the root, covering the whole document (Reference URI=""), SignedInfo canonicalized with C14N 1.1,
/// and cryptographically valid for the X.509 certificate in KeyInfo, which must be within its validity period.
/// <para>
/// This proves integrity and possession of the signing key only. It does NOT establish that the signer is trusted under
/// the DBNAlliance Certificate Policy: the DBNAlliance CA trust anchors are not available yet, and neither the OS root
/// store nor the embedded certificate may stand in for them. Callers must treat the signer chain as untrusted.
/// </para>
/// </summary>
internal static class DbnSmpSignatureVerifier
{
    private static readonly HashSet<string> AllowedSignatureMethods =
    [
        "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256",
        "http://www.w3.org/2001/04/xmldsig-more#rsa-sha384",
        "http://www.w3.org/2001/04/xmldsig-more#rsa-sha512"
    ];

    private static readonly HashSet<string> AllowedDigestMethods =
    [
        "http://www.w3.org/2001/04/xmlenc#sha256",
        "http://www.w3.org/2001/04/xmldsig-more#sha384",
        "http://www.w3.org/2001/04/xmlenc#sha512"
    ];

    static DbnSmpSignatureVerifier()
    {
        // .NET has no C14N 1.1 transform; DbnCanonicalization11Transform is exact for a guarded input class and fails closed
        // otherwise. The C14N 1.0 identifier keeps its built-in implementation.
        CryptoConfig.AddAlgorithm(typeof(DbnCanonicalization11Transform), DbnProtocolIdentifiers.Canonicalization11);
    }

    /// <summary>Forces the static registration above (used by tests that create signatures).</summary>
    internal static void EnsureInitialized()
    {
    }

    public static DbnCertificate Verify(XmlDocument document, DateTimeOffset now)
    {
        var signatures = document.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl);
        if (signatures.Count != 1 || signatures[0] is not XmlElement signatureElement || signatureElement.ParentNode != document.DocumentElement)
        {
            throw Invalid("The SMP ServiceMetadata must carry exactly one enveloped signature.");
        }

        var signedXml = new SignedXml(document);
        signedXml.SafeCanonicalizationMethods.Add(DbnProtocolIdentifiers.Canonicalization11);

        try
        {
            signedXml.LoadXml(signatureElement);
        }
        catch (CryptographicException exception)
        {
            throw Invalid("The SMP ServiceMetadata signature is malformed.", exception);
        }

        var signedInfo = signedXml.SignedInfo!;
        if (signedInfo.CanonicalizationMethod != DbnProtocolIdentifiers.Canonicalization11
            || !AllowedSignatureMethods.Contains(signedInfo.SignatureMethod ?? string.Empty)
            || signedInfo.References.Count != 1
            || signedInfo.References[0] is not Reference reference
            || reference.Uri != string.Empty
            || reference.TransformChain.Count != 1
            || reference.TransformChain[0] is not XmlDsigEnvelopedSignatureTransform
            || !AllowedDigestMethods.Contains(reference.DigestMethod ?? string.Empty))
        {
            throw Invalid("The SMP ServiceMetadata signature does not follow the SMP 2.0 signing profile.");
        }

        // The declared C14N 1.1 applies to SignedInfo only: the Reference node-set (document minus signature) is converted to
        // octets with Canonical XML 1.0, as XML-DSig prescribes. SignedInfo is a subset whose omitted ancestors are the
        // Signature element and the root; exact C14N 1.1 requires no XML-namespace attributes there or inside SignedInfo.
        if (DbnCanonicalization11Transform.AncestorsOrSelfHaveXmlNamespaceAttribute(signatureElement)
            || DbnCanonicalization11Transform.FindXmlNamespaceAttribute(signatureElement) is not null)
        {
            throw Invalid("The SMP ServiceMetadata uses xml:* attributes for which exact C14N 1.1 verification is not supported.");
        }

        var certificates = signedXml.KeyInfo.OfType<KeyInfoX509Data>()
            .SelectMany(data => data.Certificates?.OfType<X509Certificate>() ?? [])
            .Select(certificate => new X509Certificate2(certificate))
            .ToList();

        // KeyInfo may carry a chain; the signing certificate is the one whose key verifies the signature.
        foreach (var certificate in certificates)
        {
            if (!SafeCheckSignature(signedXml, certificate))
            {
                continue;
            }

            if (certificate.NotBefore.ToUniversalTime() > now.UtcDateTime || certificate.NotAfter.ToUniversalTime() <= now.UtcDateTime)
            {
                throw Invalid("The SMP ServiceMetadata signing certificate is not currently valid.");
            }

            return DbnCertificateReader.FromCertificate(certificate);
        }

        throw Invalid("The SMP ServiceMetadata signature is not valid.");
    }

    private static bool SafeCheckSignature(SignedXml signedXml, X509Certificate2 certificate)
    {
        try
        {
            return signedXml.CheckSignature(certificate, verifySignatureOnly: true);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static DbnDiscoveryException Invalid(string message, Exception? inner = null) => DbnSmpXmlParser.Invalid(message, inner);
}
