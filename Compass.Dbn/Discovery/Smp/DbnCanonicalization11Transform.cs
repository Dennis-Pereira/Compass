using System.Security.Cryptography;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace Compass.Dbn.Discovery.Smp;

/// <summary>
/// Canonical XML 1.1 (http://www.w3.org/2006/12/xml-c14n11) for a guarded input class only. .NET ships no C14N 1.1
/// implementation (dotnet/runtime#132231, closed as not planned) and no maintained library provides one.
/// <para>
/// W3C C14N 1.1 differs from C14N 1.0 solely in §2.4 (Document Subsets): how xml:id, xml:base and other attributes in
/// the XML namespace are inherited from omitted ancestors. For an input whose document contains no attribute in the
/// XML namespace at all, those rules can have no effect, so the C14N 1.0 algorithm yields exactly the C14N 1.1 octets.
/// Any input containing an XML-namespace attribute is refused (fail closed) instead of being canonicalized with 1.0
/// semantics. Callers must also ensure the omitted ancestors of a re-rooted subset (e.g. SignedInfo) carry no such
/// attributes; <see cref="DbnSmpSignatureVerifier"/> does this before verification.
/// </para>
/// Public only because <see cref="CryptoConfig"/> requires visible types.
/// </summary>
public sealed class DbnCanonicalization11Transform : XmlDsigC14NTransform
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    public DbnCanonicalization11Transform()
    {
        Algorithm = DbnProtocolIdentifiers.Canonicalization11;
    }

    public override void LoadInput(object obj)
    {
        var document = obj switch
        {
            XmlDocument d => d,
            XmlNodeList { Count: > 0 } list => list[0] as XmlDocument ?? list[0]!.OwnerDocument,
            XmlNodeList => null,
            _ => throw new CryptographicException("C14N 1.1 is only supported for parsed XML node-sets.")
        };

        if (document is not null && FindXmlNamespaceAttribute(document) is { } attribute)
        {
            throw new CryptographicException($"Exact C14N 1.1 is not supported for input containing the {attribute} attribute.");
        }

        base.LoadInput(obj);
    }

    /// <summary>The qualified name of the first attribute in the XML namespace (xml:*) in the document, or null.</summary>
    internal static string? FindXmlNamespaceAttribute(XmlNode node)
    {
        if (node.Attributes is { } attributes)
        {
            foreach (XmlAttribute attribute in attributes)
            {
                if (attribute.NamespaceURI == XmlNamespace)
                {
                    return attribute.Name;
                }
            }
        }

        foreach (XmlNode child in node.ChildNodes)
        {
            if (FindXmlNamespaceAttribute(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>True when the element or any of its ancestors carries an attribute in the XML namespace.</summary>
    internal static bool AncestorsOrSelfHaveXmlNamespaceAttribute(XmlElement element)
    {
        for (XmlNode? node = element; node is XmlElement current; node = current.ParentNode)
        {
            if (current.Attributes.Cast<XmlAttribute>().Any(a => a.NamespaceURI == XmlNamespace))
            {
                return true;
            }
        }

        return false;
    }
}
