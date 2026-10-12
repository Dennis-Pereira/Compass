using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Documents.CoreInvoice;

namespace Compass.Tests.Dbn.Documents.CoreInvoice;

/// <summary>
/// A complete, valid Core Invoice input modelled on the Core Invoice Profile v1.1 §6.1 example (lines 150.00 + 100.00,
/// allowance 100.00, charge 1.00, tax 25.50, payable 176.50). Values are synthetic.
/// </summary>
internal static class CoreInvoiceTestData
{
    public const string InvoiceDataJson = """
        {
          "issueDate": "2023-03-20",
          "dueDate": "2023-04-19",
          "note": "This is an example Core Invoice",
          "buyerReference": "BR-77",
          "orderReference": { "id": "PO-4300022", "salesOrderId": "SO-9" },
          "supplier": {
            "name": "Gadgets R Us, Inc.",
            "address": { "lines": ["24 Willie Mays Plz"], "cityName": "San Francisco", "postalZone": "94107", "countrySubentityCode": "CA", "countryCode": "US" },
            "legalEntity": { "registrationName": "Gadgets R Us, Inc.", "companyId": "224466889", "companyIdSchemeId": "EIN" },
            "contact": { "name": "Accounts", "telephone": "+1 555 0100", "email": "ar@example.test" }
          },
          "customer": {
            "name": "ACME Corp.",
            "address": { "lines": ["1100 E 9th St."], "cityName": "Cleveland", "postalZone": "44114", "countrySubentityCode": "OH", "countryCode": "US" },
            "contact": { "name": "E. Presley" }
          },
          "delivery": {
            "actualDeliveryDate": "2023-03-18",
            "address": { "lines": ["Dock 4"], "cityName": "Cleveland", "countryCode": "US" }
          },
          "paymentMeans": [
            { "code": "ZZ", "paymentId": "INVOICE-10004", "payeeAccount": { "id": "1234567890123", "name": "Operating", "financialInstitutionBranchId": "54321" } }
          ],
          "paymentTerms": ["Net 30"],
          "allowanceCharges": [
            { "chargeIndicator": false, "reason": "Returning customer's discount", "amount": 100.00 },
            { "chargeIndicator": true, "reasonCode": "A020", "reason": "Plastic bag", "amount": 1.00 }
          ],
          "tax": { "taxAmount": 25.50, "taxableAmount": 151.00, "categoryId": "LT", "percent": 16.8874 },
          "lines": [
            {
              "id": "1",
              "quantity": 1,
              "unitCode": "EA",
              "lineExtensionAmount": 150.00,
              "orderLineId": "10",
              "allowanceCharges": [ { "chargeIndicator": false, "reason": "March promotion", "amount": 50.00 } ],
              "item": { "name": "Giant ballpoint pen", "sellersItemId": "GBP-1", "gtin": "4006381333931" },
              "price": { "amount": 200.00, "baseQuantity": 1 }
            },
            {
              "id": "2",
              "note": "Sheets",
              "quantity": 100,
              "lineExtensionAmount": 100.00,
              "item": { "name": "Jumbo paper sheets", "description": "Jumbo papersheets for use with matching giant ballpoint pen" },
              "price": { "amount": 1.00, "baseQuantity": 1 }
            }
          ]
        }
        """;

    public static DbnIdentifier Sender => new("EIN", "224466889");

    public static DbnIdentifier Receiver => new("GLN", "9977554433221");

    public static JsonElement InvoiceData(string json = InvoiceDataJson) => JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>The valid input with one edit applied to a mutable copy.</summary>
    public static JsonElement InvoiceData(Action<JsonObject> edit)
    {
        var node = JsonNode.Parse(InvoiceDataJson)!.AsObject();
        edit(node);
        return InvoiceData(node.ToJsonString());
    }

    public static DbnCoreInvoiceBuildRequest Request(JsonElement? invoiceData = null, decimal totalAmount = 176.50m, string currency = "USD", string invoiceNumber = "INVOICE-10004") =>
        new(invoiceNumber, currency, totalAmount, Sender, Receiver, invoiceData ?? InvoiceData());

    public static byte[] ValidXml()
    {
        var request = Request();
        var (data, errors) = DbnCoreInvoiceJsonParser.Parse(request.InvoiceData);
        Assert.Empty(errors);
        return DbnCoreInvoiceXmlBuilder.Build(request, data!, DbnCoreInvoiceTotals.Calculate(data!));
    }

    public static XDocument ValidDocument() => XDocument.Parse(System.Text.Encoding.UTF8.GetString(ValidXml()));

    public static byte[] ToBytes(XDocument document) =>
        System.Text.Encoding.UTF8.GetBytes(document.ToString(SaveOptions.DisableFormatting));

    public static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Dbn", "Documents", "CoreInvoice", "Fixtures", fileName);

    public static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    public static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
}
