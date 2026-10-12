using System.Text.RegularExpressions;
using System.Xml.Linq;
using Compass.Dbn.Documents.CoreInvoice;

namespace Compass.Tests.Dbn.Documents.CoreInvoice;

/// <summary>
/// Code-list provenance. Current Profile v1.1 validation (ISO lists from ISO's current publications) is tested
/// separately from parity with the historical, non-normative "DBNA Core Invoice Profile 1.0 Minimum.sch", which is the
/// source only for the X12 lists.
/// </summary>
public partial class DbnCoreInvoiceCodeListTests
{
    private const string SchematronFile = "DBNA Core Invoice Profile 1.0 Minimum.sch";
    private static readonly XNamespace Sch = "http://purl.oclc.org/dsdl/schematron";

    // ---- Current Profile v1.1 ISO validation ----

    [Fact]
    public void Currencies_AreCurrentIso4217TableA1()
    {
        Assert.Equal(178, DbnCoreInvoiceCodeLists.Currencies.Count); // SIX list-one.xml, published 2026-09-17
    }

    [Theory]
    [InlineData("ANG")] // replaced by XCG
    [InlineData("BGN")] // Bulgaria adopted EUR
    [InlineData("CUC")]
    [InlineData("HRK")] // Croatia adopted EUR
    [InlineData("MRO")] // replaced by MRU
    [InlineData("SLL")] // replaced by SLE
    [InlineData("STD")] // replaced by STN
    [InlineData("VEF")] // replaced by VES / VED
    [InlineData("ZWL")] // replaced by ZWG
    public void WithdrawnCurrencies_StillInTheSchematron_AreRejected(string code)
    {
        Assert.False(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, code));
        Assert.Contains(code, SchematronCodes("cbc:DocumentCurrencyCode[1]"));
    }

    [Theory]
    [InlineData("MRU")]
    [InlineData("STN")]
    [InlineData("VES")]
    [InlineData("VED")]
    [InlineData("SLE")]
    [InlineData("XCG")]
    [InlineData("ZWG")]
    [InlineData("UYW")]
    [InlineData("XAD")]
    public void CurrentCurrencies_AreAccepted(string code)
    {
        Assert.True(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, code));
    }

    [Fact]
    public void Countries_AreCurrentIso3166Alpha2()
    {
        Assert.Equal(249, DbnCoreInvoiceCodeLists.Countries.Count);
        Assert.All(DbnCoreInvoiceCodeLists.Countries, code => Assert.Matches("^[A-Z]{2}$", code));
    }

    [Theory]
    [InlineData("1A")]
    [InlineData("XI")]
    public void NonIsoCountries_FromTheSchematron_AreRejected(string code)
    {
        Assert.False(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Countries, code));
        Assert.Contains(code, SchematronCodes("cac:Country/cbc:IdentificationCode"));
    }

    [Theory]
    [InlineData("US")]
    [InlineData("SS")]
    [InlineData("BQ")]
    [InlineData("CW")]
    [InlineData("SX")]
    public void CurrentCountries_AreAccepted(string code)
    {
        Assert.True(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Countries, code));
    }

    // ---- Historical reference: how the published .sch ISO lists differ from current ISO (never used to validate) ----

    [Fact]
    public void SchematronCurrencyList_DiffersFromCurrentIso4217_ExactlyAsDocumented()
    {
        var schematron = SchematronCodes("cbc:DocumentCurrencyCode[1]");

        Assert.Equal(new[] { "ANG", "BGN", "CUC", "HRK", "MRO", "SLL", "STD", "VEF", "ZWL" }, schematron.Except(DbnCoreInvoiceCodeLists.Currencies).Order());
        Assert.Equal(new[] { "MRU", "STN", "UYW", "VED", "VES", "XAD", "XCG", "ZWG" }, DbnCoreInvoiceCodeLists.Currencies.Except(schematron).Order());
    }

    [Fact]
    public void SchematronCountryList_IsCurrentIso3166PlusTwoNonIsoEntries()
    {
        var schematron = SchematronCodes("cac:Country/cbc:IdentificationCode");

        Assert.Equal(new[] { "1A", "XI" }, schematron.Except(DbnCoreInvoiceCodeLists.Countries).Order());
        Assert.Empty(DbnCoreInvoiceCodeLists.Countries.Except(schematron));
    }

    // ---- X12 lists: the published DBN .sch is the source actually used, so it must match exactly ----

    public static TheoryData<string, string> X12Lists => new()
    {
        { "cbc:InvoicedQuantity/@unitCode", nameof(DbnCoreInvoiceCodeLists.UnitsOfMeasure) },
        { "cbc:PaymentMeansCode", nameof(DbnCoreInvoiceCodeLists.PaymentMeans) },
        { "cbc:AllowanceChargeReasonCode", nameof(DbnCoreInvoiceCodeLists.AllowanceChargeReasons) },
        { "cbc:TaxTypeCode", nameof(DbnCoreInvoiceCodeLists.TaxTypes) }
    };

    [Theory]
    [MemberData(nameof(X12Lists))]
    public void X12CodeList_MatchesPublishedDbnSchematronExactly(string context, string listName)
    {
        var expected = SchematronCodes(context);
        var actual = (IReadOnlySet<string>)typeof(DbnCoreInvoiceCodeLists).GetField(listName)!.GetValue(null)!;

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, actual.Count);
        Assert.All(expected, code => Assert.Contains(code, actual));
        Assert.All(actual, code => Assert.Matches("^[A-Za-z0-9]+$", code));
    }

    [Fact]
    public void X12Lists_AreNotModernised_ProfileExamplePaymentCodeTIsStillRejected()
    {
        // Core Invoice Profile v1.1 §6.1 uses PaymentMeansCode "T", which the published DBN list does not contain.
        Assert.False(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.PaymentMeans, "T"));
    }

    [Fact]
    public void NoExemptList_ExistsSoOnlyX12TaxTypesAreAccepted()
    {
        Assert.Equal(104, DbnCoreInvoiceCodeLists.TaxTypes.Count);
        Assert.Null(typeof(DbnCoreInvoiceCodeLists).GetField("TaxExemptions"));
    }

    // ---- Schematron artefact itself ----

    [Fact]
    public void Schematron_HasExactlyTheNineKnownAssertions()
    {
        var document = XDocument.Load(CoreInvoiceTestData.FixturePath(SchematronFile));

        Assert.Equal(9, document.Descendants(Sch + "assert").Count());
        Assert.Equal(
            new[]
            {
                "cbc:UBLVersionID[1]", "cbc:ProfileID[1]", "cbc:CustomizationID[1]", "cbc:DocumentCurrencyCode[1]",
                "cac:Country/cbc:IdentificationCode", "cbc:InvoicedQuantity/@unitCode", "cbc:PaymentMeansCode",
                "cbc:AllowanceChargeReasonCode", "cbc:TaxTypeCode"
            },
            document.Descendants(Sch + "rule").Select(r => (string)r.Attribute("context")!));
    }

    [Fact]
    public void Matching_IsCaseInsensitive_AndRejectsEmbeddedSpaces()
    {
        Assert.True(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, "usd"));
        Assert.True(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, " USD "));
        Assert.False(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, "US D"));
        Assert.False(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, ""));
        Assert.False(DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, null));
    }

    /// <summary>Codes of one .sch assertion, split on all whitespace (the tax type list also uses U+00A0).</summary>
    private static HashSet<string> SchematronCodes(string context)
    {
        var document = XDocument.Load(CoreInvoiceTestData.FixturePath(SchematronFile));
        var test = (string)document.Descendants(Sch + "rule").Single(r => (string)r.Attribute("context")! == context).Element(Sch + "assert")!.Attribute("test")!;
        return ListPattern().Match(test).Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
    }

    [GeneratedRegex(@"contains\('(.*?)', concat", RegexOptions.Singleline)]
    private static partial Regex ListPattern();
}
