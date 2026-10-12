using System.Text;
using System.Xml.Linq;
using Compass.Dbn.Documents.CoreInvoice;
using static Compass.Tests.Dbn.Documents.CoreInvoice.CoreInvoiceTestData;

namespace Compass.Tests.Dbn.Documents.CoreInvoice;

public class DbnCoreInvoiceXmlBuilderTests
{
    [Fact]
    public void Output_IsUtf8WithoutBom_WithDeclaration()
    {
        var xml = ValidXml();

        Assert.False(xml.Length >= 3 && xml[0] == 0xEF && xml[1] == 0xBB && xml[2] == 0xBF);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", Encoding.UTF8.GetString(xml));
    }

    [Fact]
    public void Root_DeclaresOnlyUblNamespaces_AndNoSchemaLocation()
    {
        var root = ValidDocument().Root!;

        Assert.Equal(XName.Get("Invoice", "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2"), root.Name);
        var declarations = root.Attributes().Where(a => a.IsNamespaceDeclaration).Select(a => a.Value).OrderBy(v => v).ToList();
        Assert.Equal(new[] { Cac.NamespaceName, Cbc.NamespaceName, "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2" }.OrderBy(v => v), declarations);
        Assert.DoesNotContain(ValidDocument().Descendants().Attributes(), a => a.Name.LocalName == "schemaLocation");
    }

    [Fact]
    public void TopLevelElements_FollowUblOrder()
    {
        var names = ValidDocument().Root!.Elements().Select(e => e.Name.LocalName).Distinct().ToList();

        Assert.Equal(new[]
        {
            "UBLVersionID", "CustomizationID", "ProfileID", "ID", "IssueDate", "DueDate", "Note", "DocumentCurrencyCode",
            "BuyerReference", "OrderReference", "AccountingSupplierParty", "AccountingCustomerParty", "Delivery",
            "PaymentMeans", "PaymentTerms", "AllowanceCharge", "TaxTotal", "LegalMonetaryTotal", "InvoiceLine"
        }, names);
    }

    [Fact]
    public void ProtocolValues_ComeFromDbnProtocolIdentifiers()
    {
        var root = ValidDocument().Root!;

        Assert.Equal("2.3", root.Element(Cbc + "UBLVersionID")!.Value);
        Assert.Equal("urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##DBNAlliance-1.0-data-Core", root.Element(Cbc + "CustomizationID")!.Value);
        Assert.Equal("bdx:noprocess", root.Element(Cbc + "ProfileID")!.Value);
        Assert.Null(root.Element(Cbc + "InvoiceTypeCode")); // not part of the Core Invoice Profile v1.1 data model
    }

    [Fact]
    public void AuthoritativeValues_OverrideNothingFromInvoiceData()
    {
        var root = ValidDocument().Root!;

        Assert.Equal("INVOICE-10004", root.Element(Cbc + "ID")!.Value);
        Assert.Equal("USD", root.Element(Cbc + "DocumentCurrencyCode")!.Value);
        Assert.All(root.Descendants().Attributes("currencyID"), a => Assert.Equal("USD", a.Value));
    }

    [Fact]
    public void Parties_UseParticipantIdentifiersAsPartyIdentification_NotEndpointId()
    {
        var root = ValidDocument().Root!;
        var supplierId = root.Element(Cac + "AccountingSupplierParty")!.Element(Cac + "Party")!.Element(Cac + "PartyIdentification")!.Element(Cbc + "ID")!;
        var customerId = root.Element(Cac + "AccountingCustomerParty")!.Element(Cac + "Party")!.Element(Cac + "PartyIdentification")!.Element(Cbc + "ID")!;

        Assert.Equal(("EIN", "224466889"), (supplierId.Attribute("schemeID")!.Value, supplierId.Value));
        Assert.Equal(("GLN", "9977554433221"), (customerId.Attribute("schemeID")!.Value, customerId.Value));
        Assert.Empty(root.Descendants(Cbc + "EndpointID"));
    }

    [Fact]
    public void PartyChildren_FollowUblOrder()
    {
        var party = ValidDocument().Root!.Element(Cac + "AccountingSupplierParty")!.Element(Cac + "Party")!;

        Assert.Equal(new[] { "PartyIdentification", "PartyName", "PostalAddress", "PartyLegalEntity", "Contact" }, party.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(new[] { "CityName", "PostalZone", "CountrySubentityCode", "AddressLine", "Country" },
            party.Element(Cac + "PostalAddress")!.Elements().Select(e => e.Name.LocalName));
    }

    [Fact]
    public void Totals_AreComputed()
    {
        var totals = ValidDocument().Root!.Element(Cac + "LegalMonetaryTotal")!;

        Assert.Equal(new[] { "LineExtensionAmount", "TaxExclusiveAmount", "TaxInclusiveAmount", "AllowanceTotalAmount", "ChargeTotalAmount", "PayableAmount" },
            totals.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("250.00", totals.Element(Cbc + "LineExtensionAmount")!.Value);
        Assert.Equal("100.00", totals.Element(Cbc + "AllowanceTotalAmount")!.Value);
        Assert.Equal("1.00", totals.Element(Cbc + "ChargeTotalAmount")!.Value);
        Assert.Equal("151.00", totals.Element(Cbc + "TaxExclusiveAmount")!.Value);
        Assert.Equal("176.50", totals.Element(Cbc + "TaxInclusiveAmount")!.Value);
        Assert.Equal("176.50", totals.Element(Cbc + "PayableAmount")!.Value);
    }

    [Fact]
    public void Totals_OmitAllowanceAndChargeTotals_WhenThereAreNone()
    {
        var request = Request(InvoiceData(o => o.Remove("allowanceCharges")), 275.50m);
        var (data, _) = DbnCoreInvoiceJsonParser.Parse(request.InvoiceData);
        var totals = DbnCoreInvoiceTotals.Calculate(data!);

        Assert.Null(totals.AllowanceTotalAmount);
        Assert.Null(totals.ChargeTotalAmount);
        Assert.Equal(275.50m, totals.PayableAmount);
    }

    [Fact]
    public void Tax_UsesTaxCategoryIdAndTaxSchemeTax()
    {
        var subtotal = ValidDocument().Root!.Element(Cac + "TaxTotal")!.Element(Cac + "TaxSubtotal")!;
        var category = subtotal.Element(Cac + "TaxCategory")!;

        Assert.Equal(new[] { "TaxableAmount", "TaxAmount", "TaxCategory" }, subtotal.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("LT", category.Element(Cbc + "ID")!.Value);
        Assert.Equal("TAX", category.Element(Cac + "TaxScheme")!.Element(Cbc + "ID")!.Value);
        Assert.Empty(ValidDocument().Descendants(Cbc + "TaxTypeCode"));
    }

    [Fact]
    public void Line_FollowsUblOrder()
    {
        var line = ValidDocument().Root!.Elements(Cac + "InvoiceLine").First();

        Assert.Equal(new[] { "ID", "InvoicedQuantity", "LineExtensionAmount", "OrderLineReference", "AllowanceCharge", "Item", "Price" },
            line.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("EA", line.Element(Cbc + "InvoicedQuantity")!.Attribute("unitCode")!.Value);
        Assert.Equal(new[] { "Name", "SellersItemIdentification", "StandardItemIdentification" }, line.Element(Cac + "Item")!.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("GTIN", line.Element(Cac + "Item")!.Element(Cac + "StandardItemIdentification")!.Element(Cbc + "ID")!.Attribute("schemeID")!.Value);
    }

    [Fact]
    public void Delivery_UsesDeliveryLocationAddress()
    {
        var delivery = ValidDocument().Root!.Element(Cac + "Delivery")!;

        Assert.Equal(new[] { "ActualDeliveryDate", "DeliveryLocation" }, delivery.Elements().Select(e => e.Name.LocalName));
        Assert.NotNull(delivery.Element(Cac + "DeliveryLocation")!.Element(Cac + "Address")!.Element(Cac + "Country"));
    }

    [Fact]
    public void Text_IsEscapedByTheWriter()
    {
        var request = Request(InvoiceData(o => o["note"] = "<script>&\"'</script>]]>"));
        var (data, _) = DbnCoreInvoiceJsonParser.Parse(request.InvoiceData);
        var xml = Encoding.UTF8.GetString(DbnCoreInvoiceXmlBuilder.Build(request, data!, DbnCoreInvoiceTotals.Calculate(data!)));

        Assert.DoesNotContain("<script>", xml);
        Assert.Equal("<script>&\"'</script>]]>", XDocument.Parse(xml).Root!.Element(Cbc + "Note")!.Value);
    }
}
