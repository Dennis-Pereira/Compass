using System.Text;
using System.Xml.Linq;
using Compass.Dbn.Documents.CoreInvoice;
using Compass.Dbn.Documents.Validation;
using static Compass.Tests.Dbn.Documents.CoreInvoice.CoreInvoiceTestData;

namespace Compass.Tests.Dbn.Documents.CoreInvoice;

public class DbnCoreInvoiceSchemaValidatorTests
{
    [Fact]
    public void EmbeddedSchemas_CompileFromThePackagedOfficialFiles()
    {
        var set = DbnCoreInvoiceSchemaValidator.CompiledSchemaSet;

        Assert.True(set.IsCompiled);
        Assert.Contains(set.Schemas().Cast<System.Xml.Schema.XmlSchema>(), s => s.TargetNamespace == "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2");
        Assert.Equal(16, typeof(DbnCoreInvoiceSchemaValidator).Assembly.GetManifestResourceNames().Count(n => n.EndsWith(".xsd", StringComparison.Ordinal)));
    }

    [Fact]
    public void GeneratedInvoice_IsSchemaValid()
    {
        Assert.Empty(DbnCoreInvoiceSchemaValidator.Validate(ValidXml()));
    }

    [Fact]
    public void ElementsOutOfOrder_AreRejected()
    {
        var document = ValidDocument();
        var dueDate = document.Root!.Element(Cbc + "DueDate")!;
        dueDate.Remove();
        document.Root.Element(Cbc + "DocumentCurrencyCode")!.AddAfterSelf(dueDate);

        AssertSchemaError(document);
    }

    [Fact]
    public void UnknownElement_IsRejected()
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + "Note")!.AddAfterSelf(new XElement(Cbc + "NotAUblElement", "x"));

        AssertSchemaError(document);
    }

    [Fact]
    public void ForeignNamespaceElement_IsRejected()
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + "Note")!.AddAfterSelf(new XElement(XNamespace.Get("urn:example:other") + "Extra", "x"));

        AssertSchemaError(document);
    }

    [Fact]
    public void InvalidDecimal_IsRejected_WithoutEchoingTheValue()
    {
        var document = ValidDocument();
        document.Root!.Element(Cac + "LegalMonetaryTotal")!.Element(Cbc + "PayableAmount")!.Value = "SECRET-1e3";

        var errors = AssertSchemaError(document);
        Assert.All(errors, e => Assert.DoesNotContain("SECRET", e.Message + e.Location));
    }

    [Fact]
    public void MissingCurrencyId_IsRejected()
    {
        var document = ValidDocument();
        document.Root!.Element(Cac + "LegalMonetaryTotal")!.Element(Cbc + "PayableAmount")!.Attribute("currencyID")!.Remove();

        AssertSchemaError(document);
    }

    [Fact]
    public void InvalidDate_IsRejected()
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + "IssueDate")!.Value = "2023-13-45";

        AssertSchemaError(document);
    }

    [Fact]
    public void MissingInvoiceLine_IsRejected()
    {
        var document = ValidDocument();
        document.Root!.Elements(Cac + "InvoiceLine").Remove();

        AssertSchemaError(document);
    }

    [Fact]
    public void Dtd_IsProhibited()
    {
        const string xml = "<?xml version=\"1.0\"?><!DOCTYPE Invoice [<!ENTITY x \"y\">]><Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\">&x;</Invoice>";

        var error = Assert.Single(DbnCoreInvoiceSchemaValidator.Validate(Encoding.UTF8.GetBytes(xml)));
        Assert.Equal("XML_MALFORMED", error.Code);
    }

    [Fact]
    public void ExternalEntity_IsNeverResolved()
    {
        var path = Path.Combine(Path.GetTempPath(), $"compass-xxe-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "LEAKED");
        try
        {
            var xml = $"<?xml version=\"1.0\"?><!DOCTYPE Invoice [<!ENTITY x SYSTEM \"{new Uri(path).AbsoluteUri}\">]><Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\">&x;</Invoice>";

            var errors = DbnCoreInvoiceSchemaValidator.Validate(Encoding.UTF8.GetBytes(xml));

            Assert.Equal("XML_MALFORMED", Assert.Single(errors).Code);
            Assert.All(errors, e => Assert.DoesNotContain("LEAKED", e.Message + e.Location));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SchemaLocationHints_AreIgnored()
    {
        var document = ValidDocument();
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
        document.Root!.Add(new XAttribute(XNamespace.Xmlns + "xsi", xsi.NamespaceName),
            new XAttribute(xsi + "schemaLocation", "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2 http://127.0.0.1:1/never.xsd"));

        Assert.Empty(DbnCoreInvoiceSchemaValidator.Validate(ToBytes(document)));
    }

    [Fact]
    public void MalformedXml_IsReported()
    {
        var error = Assert.Single(DbnCoreInvoiceSchemaValidator.Validate(Encoding.UTF8.GetBytes("<Invoice><unclosed></Invoice>")));

        Assert.Equal("XML_MALFORMED", error.Code);
        Assert.Equal(DbnDocumentValidationLayer.UblSchema, error.Layer);
    }

    private static IReadOnlyList<DbnDocumentValidationError> AssertSchemaError(XDocument document)
    {
        var errors = DbnCoreInvoiceSchemaValidator.Validate(ToBytes(document));

        Assert.NotEmpty(errors);
        Assert.All(errors, e => Assert.Equal(DbnDocumentValidationLayer.UblSchema, e.Layer));
        return errors;
    }
}
