using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using Compass.Dbn.Discovery.Models;
using static Compass.Dbn.Discovery.DbnProtocolIdentifiers;

namespace Compass.Dbn.Discovery.Smp;

/// <summary>
/// Secure parsing of SMP 2.0 ServiceGroup and ServiceMetadata (DBN SMP Profile v1.0 §5). Only direct children are read,
/// so content inside signatures or extensions is never mistaken for metadata.
/// </summary>
internal static partial class DbnSmpXmlParser
{
    /// <summary>Well-formedness only; DTDs and external resources are refused (no XXE). Size is bounded by the caller.</summary>
    public static XmlDocument Load(byte[] content)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 0
        };

        // PreserveWhitespace keeps the document byte-faithful for signature verification.
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content), settings);
            document.Load(reader);
        }
        catch (XmlException exception)
        {
            throw Invalid("The SMP response is not well-formed XML.", exception);
        }

        return document;
    }

    public static DbnServiceGroup ParseServiceGroup(XmlDocument document)
    {
        var root = RequireRoot(document, "ServiceGroup", ServiceGroupNamespace);
        RequireVersion(root);

        var participant = ReadIdentifier(RequireChild(root, BasicComponentsNamespace, "ParticipantID"), requireScheme: true);
        var references = Children(root, AggregateComponentsNamespace, "ServiceReference")
            .Select(reference => ReadIdentifier(RequireChild(reference, BasicComponentsNamespace, "ID"), requireScheme: true))
            .ToList();

        return new DbnServiceGroup(participant, references);
    }

    public static DbnServiceMetadata ParseServiceMetadata(XmlDocument document, DateTimeOffset now)
    {
        var root = RequireRoot(document, "ServiceMetadata", ServiceMetadataNamespace);
        RequireVersion(root);

        var documentType = ReadIdentifier(RequireChild(root, BasicComponentsNamespace, "ID"), requireScheme: true);
        var participant = ReadIdentifier(RequireChild(root, BasicComponentsNamespace, "ParticipantID"), requireScheme: true);

        var groups = Children(root, AggregateComponentsNamespace, "ProcessMetadata").Select(ParseProcessMetadata).ToList();
        if (groups.Count == 0)
        {
            throw Invalid("The SMP ServiceMetadata has no ProcessMetadata.");
        }

        // Signature last: nothing above is trusted for use until the whole document has verified.
        var signingCertificate = DbnSmpSignatureVerifier.Verify(document, now);

        return new DbnServiceMetadata(participant, documentType, groups, signingCertificate);
    }

    /// <summary>xsd:date, optionally with a time zone; the instant is midnight at the start of that date.</summary>
    internal static DateTimeOffset ParseXsdDate(string text)
    {
        var match = XsdDatePattern().Match(text.Trim());
        if (!match.Success)
        {
            throw Invalid("The SMP response contains an invalid date.");
        }

        var date = DateTime.ParseExact(match.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var zone = match.Groups["zone"].Value;
        var offset = zone is "" or "Z" ? TimeSpan.Zero : TimeSpan.ParseExact(zone[1..], @"hh\:mm", CultureInfo.InvariantCulture) * (zone[0] == '-' ? -1 : 1);

        return new DateTimeOffset(date, offset);
    }

    private static DbnProcessMetadata ParseProcessMetadata(XmlElement group)
    {
        var processes = Children(group, AggregateComponentsNamespace, "Process")
            .Select(process => ReadIdentifier(RequireChild(process, BasicComponentsNamespace, "ID"), requireScheme: false))
            .ToList();

        var endpoints = Children(group, AggregateComponentsNamespace, "Endpoint").Select(ParseEndpoint).ToList();

        var redirect = OptionalChild(group, AggregateComponentsNamespace, "Redirect");
        var publisherUri = redirect is null ? null : RequireText(RequireChild(redirect, BasicComponentsNamespace, "PublisherURI"));

        // SMP Profile v1.0 §5.3: either one Redirect or one or more Endpoints, never both and never neither.
        if ((endpoints.Count > 0) == (publisherUri is not null))
        {
            throw Invalid("The SMP ProcessMetadata must contain either endpoints or a redirect.");
        }

        return new DbnProcessMetadata(processes, endpoints, publisherUri);
    }

    private static DbnSmpEndpoint ParseEndpoint(XmlElement endpoint) => new(
        RequireText(RequireChild(endpoint, BasicComponentsNamespace, "TransportProfileID")),
        RequireText(RequireChild(endpoint, BasicComponentsNamespace, "AddressURI")),
        OptionalDate(endpoint, "ActivationDate"),
        OptionalDate(endpoint, "ExpirationDate"),
        Children(endpoint, AggregateComponentsNamespace, "Certificate").Select(ParseCertificate).ToList());

    private static DbnSmpCertificate ParseCertificate(XmlElement certificate)
    {
        var content = RequireChild(certificate, BasicComponentsNamespace, "ContentBinaryObject");

        return new DbnSmpCertificate(
            RequireText(RequireChild(certificate, BasicComponentsNamespace, "TypeCode")),
            content.HasAttribute("mimeCode") ? content.GetAttribute("mimeCode").Trim() : null,
            string.Concat(content.InnerText.Where(c => !char.IsWhiteSpace(c))),
            OptionalDate(certificate, "ActivationDate"),
            OptionalDate(certificate, "ExpirationDate"));
    }

    private static XmlElement RequireRoot(XmlDocument document, string localName, string namespaceUri)
    {
        var root = document.DocumentElement;
        if (root is null || root.LocalName != localName || root.NamespaceURI != namespaceUri)
        {
            throw Invalid($"The SMP response is not an SMP 2.0 {localName}.");
        }

        return root;
    }

    private static void RequireVersion(XmlElement root)
    {
        if (RequireText(RequireChild(root, BasicComponentsNamespace, "SMPVersionID")) != SmpVersion)
        {
            throw Invalid("The SMP response has an unsupported SMPVersionID.");
        }
    }

    private static DbnIdentifier ReadIdentifier(XmlElement element, bool requireScheme)
    {
        var identifier = new DbnIdentifier(element.GetAttribute("schemeID"), element.InnerText);
        if (identifier.Value.Length == 0 || (requireScheme && identifier.Scheme is null))
        {
            throw Invalid($"The SMP response contains an incomplete {element.LocalName}.");
        }

        return identifier;
    }

    private static DateTimeOffset? OptionalDate(XmlElement parent, string localName) =>
        OptionalChild(parent, BasicComponentsNamespace, localName) is { } element ? ParseXsdDate(element.InnerText) : null;

    private static IEnumerable<XmlElement> Children(XmlElement parent, string namespaceUri, string localName) =>
        parent.ChildNodes.OfType<XmlElement>().Where(e => e.LocalName == localName && e.NamespaceURI == namespaceUri);

    private static XmlElement? OptionalChild(XmlElement parent, string namespaceUri, string localName)
    {
        var matches = Children(parent, namespaceUri, localName).Take(2).ToList();
        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw Invalid($"The SMP response repeats {localName}.")
        };
    }

    private static XmlElement RequireChild(XmlElement parent, string namespaceUri, string localName) =>
        OptionalChild(parent, namespaceUri, localName) ?? throw Invalid($"The SMP response is missing {localName}.");

    private static string RequireText(XmlElement element)
    {
        var text = element.InnerText.Trim();
        return text.Length > 0 ? text : throw Invalid($"The SMP response has an empty {element.LocalName}.");
    }

    internal static DbnDiscoveryException Invalid(string message, Exception? inner = null) =>
        new(DbnDiscoveryFailureKind.InvalidSmpResponse, message, inner);

    [GeneratedRegex(@"^(?<date>\d{4}-\d{2}-\d{2})(?<zone>Z|[+-]\d{2}:\d{2})?$")]
    private static partial Regex XsdDatePattern();
}
