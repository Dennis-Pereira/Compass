using System.Reflection;
using System.Xml;
using System.Xml.Schema;
using Compass.Dbn.Documents.Validation;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// Validates a document against the official OASIS UBL 2.3 Invoice schema, compiled once from the schemas embedded in
/// this assembly. Nothing is ever fetched: the resolver serves only embedded:///xsd/... from the packaged resources and
/// refuses everything else. Instance documents are read with DTDs prohibited and no resolver (no XXE, no external
/// entities, xsi:schemaLocation ignored). Error messages never echo document content.
/// </summary>
internal static class DbnCoreInvoiceSchemaValidator
{
    private const string MainSchemaUri = "embedded:///xsd/maindoc/UBL-Invoice-2.3.xsd";

    private static readonly Lazy<XmlSchemaSet> SchemaSet = new(CompileSchemaSet, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Validates against the UBL 2.3 Invoice schema. Malformed XML is reported as a single schema error.</summary>
    public static IReadOnlyList<DbnDocumentValidationError> Validate(byte[] xml)
    {
        var errors = new List<DbnDocumentValidationError>();
        var settings = CreateInstanceReaderSettings();
        settings.ValidationType = ValidationType.Schema;
        settings.Schemas = SchemaSet.Value;
        settings.ValidationFlags = XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (sender, args) =>
        {
            // Warnings (e.g. undeclared content validated laxly) are treated as errors: fail closed.
            var element = (sender as XmlReader)?.Name;
            var location = $"{(string.IsNullOrEmpty(element) ? "document" : element)} (line {args.Exception.LineNumber}, position {args.Exception.LinePosition})";
            errors.Add(new DbnDocumentValidationError(
                DbnDocumentValidationLayer.UblSchema,
                args.Severity == XmlSeverityType.Error ? "UBL_XSD_INVALID" : "UBL_XSD_WARNING",
                "The document does not conform to the OASIS UBL 2.3 Invoice schema.",
                location));
        };

        try
        {
            using var stream = new MemoryStream(xml, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
            }
        }
        catch (XmlException exception)
        {
            // Findings made before the document broke off are meaningless; report only that it is not well-formed.
            errors.Clear();
            errors.Add(new DbnDocumentValidationError(
                DbnDocumentValidationLayer.UblSchema,
                "XML_MALFORMED",
                "The document is not well-formed XML or uses a prohibited construct (such as a DTD).",
                $"line {exception.LineNumber}, position {exception.LinePosition}"));
        }

        return errors;
    }

    /// <summary>Secure settings for reading any instance document: no DTD, no resolver, no external content.</summary>
    internal static XmlReaderSettings CreateInstanceReaderSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = false,
        CloseInput = false
    };

    /// <summary>Exposed for tests: forces compilation and returns the compiled set.</summary>
    internal static XmlSchemaSet CompiledSchemaSet => SchemaSet.Value;

    private static XmlSchemaSet CompileSchemaSet()
    {
        var schemaSet = new XmlSchemaSet { XmlResolver = new EmbeddedSchemaResolver() };
        var compileErrors = new List<string>();
        schemaSet.ValidationEventHandler += (_, args) => compileErrors.Add(args.Message);

        // XmlSchemaSet applies the DtdProcessing of this reader to every included/imported schema. None of the packaged
        // schemas has a DTD (the W3C xmldsig DOCTYPE survives only inside a comment), so DTDs are prohibited here too.
        var readerSettings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using (var stream = EmbeddedSchemaResolver.Open(new Uri(MainSchemaUri)))
        using (var reader = XmlReader.Create(stream, readerSettings, MainSchemaUri))
        {
            schemaSet.Add(null, reader);
        }

        schemaSet.Compile();
        if (compileErrors.Count > 0 || !schemaSet.IsCompiled)
        {
            // Compile messages concern only the packaged schemas, never instance documents.
            throw new InvalidOperationException($"The embedded UBL 2.3 schemas failed to compile: {string.Join(" | ", compileErrors)}");
        }

        return schemaSet;
    }

    /// <summary>Serves embedded:///xsd/{path} from the assembly's UBL-2.3/xsd/{path} resources; refuses anything else.</summary>
    private sealed class EmbeddedSchemaResolver : XmlResolver
    {
        private const string ResourcePrefix = "UBL-2.3/xsd/";
        private static readonly Assembly ResourceAssembly = typeof(EmbeddedSchemaResolver).Assembly;

        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            if (ofObjectToReturn is not null && ofObjectToReturn != typeof(Stream) && ofObjectToReturn != typeof(object))
            {
                throw new XmlException("Unsupported schema entity type.");
            }

            return Open(absoluteUri);
        }

        public static Stream Open(Uri absoluteUri)
        {
            if (!absoluteUri.IsAbsoluteUri || absoluteUri.Scheme != "embedded" || !absoluteUri.AbsolutePath.StartsWith("/xsd/", StringComparison.Ordinal))
            {
                throw new XmlException("Only embedded UBL 2.3 schemas may be resolved.");
            }

            // Resource names always use '/' (normalised in Compass.Dbn.csproj).
            return ResourceAssembly.GetManifestResourceStream(ResourcePrefix + absoluteUri.AbsolutePath["/xsd/".Length..])
                ?? throw new XmlException("The requested schema is not packaged.");
        }
    }
}
