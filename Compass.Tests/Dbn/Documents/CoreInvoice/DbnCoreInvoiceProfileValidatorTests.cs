using System.Xml.Linq;
using Compass.Dbn.Documents.CoreInvoice;
using Compass.Dbn.Documents.Validation;
using static Compass.Tests.Dbn.Documents.CoreInvoice.CoreInvoiceTestData;

namespace Compass.Tests.Dbn.Documents.CoreInvoice;

public class DbnCoreInvoiceProfileValidatorTests
{
    [Fact]
    public void GeneratedInvoice_PassesAllProfileRules()
    {
        Assert.Empty(DbnCoreInvoiceProfileValidator.Validate(ValidDocument()));
    }

    // ---- DBNA-SCH-01..09: the published Schematron assertions ----

    [Theory]
    [InlineData("UBLVersionID", "2.1", "DBNA-SCH-01")]
    [InlineData("ProfileID", "urn:other:process", "DBNA-SCH-02")]
    [InlineData("CustomizationID", "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##DBNAlliance-1.0-data-Extended", "DBNA-SCH-03")]
    [InlineData("DocumentCurrencyCode", "XYZ", "DBNA-SCH-04")]
    public void FixedValuesAndCurrency_AreEnforced(string element, string value, string rule)
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + element)!.Value = value;

        AssertRule(document, rule);
    }

    [Fact]
    public void CountryCode_MustBeInIsoList()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cbc + "IdentificationCode").First().Value = "QQ";

        AssertRule(document, "DBNA-SCH-05");
    }

    [Theory]
    [InlineData("XI")]
    [InlineData("1A")]
    public void NonIsoCountryCodes_FromThe10Schematron_AreRejected(string code)
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cbc + "IdentificationCode").First().Value = code;

        AssertRule(document, "DBNA-SCH-05");
    }

    [Theory]
    [InlineData("HRK", false)]
    [InlineData("STN", true)]
    public void DocumentCurrency_UsesCurrentIso4217(string code, bool valid)
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + "DocumentCurrencyCode")!.Value = code;
        foreach (var amount in document.Root.Descendants().Attributes("currencyID"))
        {
            amount.Value = code;
        }

        var errors = DbnCoreInvoiceProfileValidator.Validate(document);

        Assert.Equal(valid, errors.Count == 0);
        Assert.Equal(!valid, errors.Any(e => e.Code == "DBNA-SCH-04"));
    }

    [Fact]
    public void UnitCode_MustBeInX12List()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cbc + "InvoicedQuantity").First().Attribute("unitCode")!.Value = "NOTAUNIT";

        AssertRule(document, "DBNA-SCH-06");
    }

    [Fact]
    public void PaymentMeansCode_MustBeInX12List()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cbc + "PaymentMeansCode").First().Value = "T"; // used by the profile's own example

        AssertRule(document, "DBNA-SCH-07");
    }

    [Fact]
    public void AllowanceChargeReasonCode_MustBeInX12List()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cbc + "AllowanceChargeReasonCode").First().Value = "B999";

        AssertRule(document, "DBNA-SCH-08");
    }

    [Fact]
    public void TaxTypeCode_IsCheckedWhereverItAppears()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cac + "TaxScheme").First().Add(new XElement(Cbc + "TaxTypeCode", "NOPE"));

        AssertRule(document, "DBNA-SCH-09");
    }

    [Fact]
    public void Codes_AreCaseInsensitive_PerProfileSection51()
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + "DocumentCurrencyCode")!.Value = "usd";
        document.Root.Descendants(Cbc + "IdentificationCode").First().Value = "us";
        document.Root.Descendants(Cbc + "InvoicedQuantity").First().Attribute("unitCode")!.Value = "ea";
        document.Root.Descendants(Cbc + "PaymentMeansCode").First().Value = "zz";
        document.Root.Descendants(Cbc + "AllowanceChargeReasonCode").First().Value = "a020";

        Assert.Empty(DbnCoreInvoiceProfileValidator.Validate(document));
    }

    // ---- DBNA-CI: Core Invoice Profile v1.1 normative rules ----

    [Fact]
    public void WrongRoot_IsRejected()
    {
        AssertRule(XDocument.Parse("<CreditNote xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2\"/>"), "DBNA-CI-01");
    }

    [Theory]
    [InlineData("UBLVersionID")]
    [InlineData("CustomizationID")]
    [InlineData("ProfileID")]
    [InlineData("DocumentCurrencyCode")]
    public void MandatoryHeaderElements_AreRequired(string element)
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + element)!.Remove();

        AssertRule(document, "DBNA-CI-01");
    }

    [Theory]
    [InlineData("LineExtensionAmount")]
    [InlineData("TaxExclusiveAmount")]
    [InlineData("TaxInclusiveAmount")]
    public void MandatoryMonetaryTotals_AreRequired(string element)
    {
        var document = ValidDocument();
        document.Root!.Element(Cac + "LegalMonetaryTotal")!.Element(Cbc + element)!.Remove();

        AssertRule(document, "DBNA-CI-01");
    }

    [Fact]
    public void PartyIdentification_RequiresSchemeId()
    {
        var document = ValidDocument();
        Party(document, "AccountingCustomerParty").Element(Cac + "PartyIdentification")!.Element(Cbc + "ID")!.Attribute("schemeID")!.Remove();

        AssertRule(document, "DBNA-CI-02");
    }

    [Fact]
    public void PartyIdentification_IsExactlyOne()
    {
        var document = ValidDocument();
        var identification = Party(document, "AccountingSupplierParty").Element(Cac + "PartyIdentification")!;
        identification.AddAfterSelf(new XElement(identification));

        AssertRule(document, "DBNA-CI-02");
    }

    [Fact]
    public void Party_RequiresPostalAddress()
    {
        var document = ValidDocument();
        Party(document, "AccountingCustomerParty").Element(Cac + "PostalAddress")!.Remove();

        AssertRule(document, "DBNA-CI-02");
    }

    [Fact]
    public void Address_RequiresCountry()
    {
        var document = ValidDocument();
        document.Root!.Element(Cac + "Delivery")!.Descendants(Cac + "Country").Remove();

        AssertRule(document, "DBNA-CI-03");
    }

    [Fact]
    public void Amounts_MustUseDocumentCurrency()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cbc + "PriceAmount").First().Attribute("currencyID")!.Value = "EUR";

        var error = AssertRule(document, "DBNA-CI-04");
        Assert.Equal("/Invoice/cac:InvoiceLine[1]/cac:Price/cbc:PriceAmount", error.Location);
    }

    [Fact]
    public void PositivePayable_RequiresDueDateOrPaymentTerms()
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + "DueDate")!.Remove();
        Assert.Empty(DbnCoreInvoiceProfileValidator.Validate(document)); // payment terms still present

        document.Root.Elements(Cac + "PaymentTerms").Remove();
        AssertRule(document, "DBNA-CI-05");
    }

    [Fact]
    public void TaxTotal_HasExactlyOneSubtotal()
    {
        var document = ValidDocument();
        var subtotal = document.Root!.Element(Cac + "TaxTotal")!.Element(Cac + "TaxSubtotal")!;
        subtotal.AddAfterSelf(new XElement(subtotal));

        AssertRule(document, "DBNA-CI-06");
    }

    [Fact]
    public void TaxCategory_MustBeX12TaxType_FailingClosedForExemptCodes()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cac + "TaxCategory").First().Element(Cbc + "ID")!.Value = "EXEMPT1";

        AssertRule(document, "DBNA-CI-07");
    }

    [Fact]
    public void TaxScheme_MustBeTax()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cac + "TaxScheme").First().Element(Cbc + "ID")!.Value = "VAT";

        AssertRule(document, "DBNA-CI-08");
    }

    [Fact]
    public void Line_RequiresPrice()
    {
        var document = ValidDocument();
        document.Root!.Elements(Cac + "InvoiceLine").First().Element(Cac + "Price")!.Remove();

        AssertRule(document, "DBNA-CI-09");
    }

    [Fact]
    public void LineIds_AreUnique()
    {
        var document = ValidDocument();
        document.Root!.Elements(Cac + "InvoiceLine").Last().Element(Cbc + "ID")!.Value = "1";

        AssertRule(document, "DBNA-CI-10");
    }

    [Theory]
    [InlineData("4006381333932", "GTIN")] // bad check digit
    [InlineData("4006381333931", "EAN")]  // wrong scheme
    [InlineData("ABC", "GTIN")]
    public void StandardItemIdentification_MustBeValidGtin(string value, string scheme)
    {
        var document = ValidDocument();
        var id = document.Root!.Descendants(Cac + "StandardItemIdentification").First().Element(Cbc + "ID")!;
        id.Value = value;
        id.Attribute("schemeID")!.Value = scheme;

        AssertRule(document, "DBNA-CI-11");
    }

    [Fact]
    public void PayeeAccount_RequiresBranch()
    {
        var document = ValidDocument();
        document.Root!.Descendants(Cac + "FinancialInstitutionBranch").Remove();

        AssertRule(document, "DBNA-CI-12");
    }

    [Theory]
    [InlineData("LineExtensionAmount", "251.00")]
    [InlineData("AllowanceTotalAmount", "99.00")]
    [InlineData("ChargeTotalAmount", "2.00")]
    [InlineData("TaxExclusiveAmount", "150.00")]
    [InlineData("TaxInclusiveAmount", "176.00")]
    [InlineData("PayableAmount", "170.00")]
    public void MonetaryTotals_MustAddUp(string element, string value)
    {
        var document = ValidDocument();
        document.Root!.Element(Cac + "LegalMonetaryTotal")!.Element(Cbc + element)!.Value = value;

        AssertRule(document, "DBNA-CI-13");
    }

    [Fact]
    public void MissingAllowanceTotal_WithDocumentAllowances_IsRejected()
    {
        var document = ValidDocument();
        document.Root!.Element(Cac + "LegalMonetaryTotal")!.Element(Cbc + "AllowanceTotalAmount")!.Remove();

        AssertRule(document, "DBNA-CI-13");
    }

    [Fact]
    public void ErrorMessages_NeverContainDocumentValues()
    {
        var document = ValidDocument();
        document.Root!.Element(Cbc + "DocumentCurrencyCode")!.Value = "SECRETCUR";
        document.Root.Descendants(Cbc + "PaymentMeansCode").First().Value = "SECRETPM";

        var errors = DbnCoreInvoiceProfileValidator.Validate(document);

        Assert.NotEmpty(errors);
        Assert.All(errors, e => Assert.DoesNotContain("SECRET", e.Message + e.Location));
    }

    private static XElement Party(XDocument document, string role) =>
        document.Root!.Element(Cac + role)!.Element(Cac + "Party")!;

    private static DbnDocumentValidationError AssertRule(XDocument document, string rule)
    {
        var errors = DbnCoreInvoiceProfileValidator.Validate(document);

        Assert.All(errors, e => Assert.Equal(DbnDocumentValidationLayer.DbnProfile, e.Layer));
        Assert.Contains(errors, e => e.Code == rule);
        return errors.First(e => e.Code == rule);
    }
}
