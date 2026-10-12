using System.Text.Json;
using System.Text.Json.Nodes;
using Compass.Dbn.Documents.CoreInvoice;
using Compass.Dbn.Documents.Validation;

namespace Compass.Tests.Dbn.Documents.CoreInvoice;

public class DbnCoreInvoiceJsonParserTests
{
    [Fact]
    public void ValidInput_ParsesEveryField()
    {
        var (data, errors) = DbnCoreInvoiceJsonParser.Parse(CoreInvoiceTestData.InvoiceData());

        Assert.Empty(errors);
        Assert.NotNull(data);
        Assert.Equal(new DateOnly(2023, 3, 20), data.IssueDate);
        Assert.Equal(new DateOnly(2023, 4, 19), data.DueDate);
        Assert.Equal("PO-4300022", data.OrderReference!.Id);
        Assert.Equal("US", data.Supplier.Address.CountryCode);
        Assert.Equal("EIN", data.Supplier.LegalEntity!.CompanyIdSchemeId);
        Assert.Equal("54321", data.PaymentMeans[0].FinancialInstitutionBranchId);
        Assert.Equal(2, data.AllowanceCharges.Count);
        Assert.True(data.AllowanceCharges[1].ChargeIndicator);
        Assert.Equal(25.50m, data.Tax!.TaxAmount);
        Assert.Equal(2, data.Lines.Count);
        Assert.Equal(200.00m, data.Lines[0].PriceAmount);
        Assert.Equal("4006381333931", data.Lines[0].Item.Gtin);
        Assert.Single(data.Lines[0].AllowanceCharges);
    }

    [Fact]
    public void Decimals_KeepTheirExactScale()
    {
        var (data, _) = DbnCoreInvoiceJsonParser.Parse(CoreInvoiceTestData.InvoiceData());

        Assert.Equal("150.00", data!.Lines[0].LineExtensionAmount.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("null")]
    public void NonObject_IsRejected(string json)
    {
        var (data, errors) = DbnCoreInvoiceJsonParser.Parse(JsonDocument.Parse(json).RootElement);

        Assert.Null(data);
        Assert.Equal("INPUT_NOT_OBJECT", Assert.Single(errors).Code);
    }

    [Fact]
    public void UnknownProperty_IsRejectedWithPath()
    {
        var errors = Parse(o => o["supplier"]!.AsObject()["endpointId"] = "x");

        var error = Assert.Single(errors);
        Assert.Equal("INPUT_UNKNOWN_PROPERTY", error.Code);
        Assert.Equal("$.supplier.endpointId", error.Location);
        Assert.Equal(DbnDocumentValidationLayer.Input, error.Layer);
    }

    [Fact]
    public void PropertyNames_AreCaseSensitive()
    {
        var errors = Parse(o =>
        {
            o["IssueDate"] = o["issueDate"]!.DeepClone();
            o.Remove("issueDate");
        });

        Assert.Contains(errors, e => e.Code == "INPUT_UNKNOWN_PROPERTY" && e.Location == "$.IssueDate");
        Assert.Contains(errors, e => e.Code == "INPUT_REQUIRED" && e.Location == "$.issueDate");
    }

    [Fact]
    public void DuplicateProperty_IsRejected()
    {
        var json = CoreInvoiceTestData.InvoiceDataJson.Replace("\"note\": \"This is an example Core Invoice\",", "\"note\": \"a\", \"note\": \"b\",");

        var (_, errors) = DbnCoreInvoiceJsonParser.Parse(CoreInvoiceTestData.InvoiceData(json));

        Assert.Contains(errors, e => e.Code == "INPUT_DUPLICATE_PROPERTY" && e.Location == "$.note");
    }

    [Theory]
    [InlineData("supplier")]
    [InlineData("customer")]
    [InlineData("issueDate")]
    [InlineData("lines")]
    public void MissingRequired_IsRejected(string property)
    {
        var errors = Parse(o => o.Remove(property));

        Assert.Contains(errors, e => e.Code == "INPUT_REQUIRED" && e.Location == $"$.{property}");
    }

    [Fact]
    public void EmptyLines_AreRejected()
    {
        var errors = Parse(o => o["lines"] = new JsonArray());

        Assert.Contains(errors, e => e.Code == "INPUT_REQUIRED" && e.Location == "$.lines");
    }

    [Theory]
    [InlineData("2023-3-20")]
    [InlineData("20/03/2023")]
    [InlineData("2023-03-20T00:00:00")]
    [InlineData("2023-02-30")]
    public void Dates_MustBeExactIsoDates(string value)
    {
        var errors = Parse(o => o["issueDate"] = value);

        Assert.Equal("INPUT_INVALID_DATE", Assert.Single(errors).Code);
    }

    [Fact]
    public void Numbers_MustBeJsonNumbers_NotStrings()
    {
        var errors = Parse(o => o["lines"]![0]!["lineExtensionAmount"] = "150.00");

        var error = Assert.Single(errors);
        Assert.Equal("INPUT_INVALID_NUMBER", error.Code);
        Assert.Equal("$.lines[0].lineExtensionAmount", error.Location);
    }

    [Fact]
    public void Numbers_OutsideDecimalRange_AreRejected()
    {
        var json = CoreInvoiceTestData.InvoiceDataJson.Replace("\"taxAmount\": 25.50", "\"taxAmount\": 1e40");

        var (_, errors) = DbnCoreInvoiceJsonParser.Parse(CoreInvoiceTestData.InvoiceData(json));

        Assert.Contains(errors, e => e.Code == "INPUT_INVALID_NUMBER" && e.Location == "$.tax.taxAmount");
    }

    [Fact]
    public void Booleans_MustBeJsonBooleans()
    {
        var errors = Parse(o => o["allowanceCharges"]![0]!["chargeIndicator"] = "false");

        Assert.Equal("INPUT_INVALID_TYPE", Assert.Single(errors).Code);
    }

    [Fact]
    public void EmptyStrings_AreRejected_RatherThanEmitted()
    {
        var errors = Parse(o => o["buyerReference"] = "  ");

        Assert.Equal("INPUT_EMPTY", Assert.Single(errors).Code);
    }

    [Fact]
    public void ControlCharacters_AreRejected()
    {
        var errors = Parse(o => o["note"] = "bad\u0001note");

        Assert.Equal("INPUT_INVALID_CHARACTERS", Assert.Single(errors).Code);
    }

    [Fact]
    public void PayeeAccount_RequiresBranch()
    {
        var errors = Parse(o => o["paymentMeans"]![0]!["payeeAccount"]!.AsObject().Remove("financialInstitutionBranchId"));

        Assert.Contains(errors, e => e.Location == "$.paymentMeans[0].payeeAccount.financialInstitutionBranchId");
    }

    [Fact]
    public void DuplicateLineIds_AreRejected()
    {
        var errors = Parse(o => o["lines"]![1]!["id"] = "1");

        Assert.Contains(errors, e => e.Code == "INPUT_DUPLICATE_LINE_ID");
    }

    [Fact]
    public void AllErrors_AreCollected_AndNeverEchoValues()
    {
        const string secret = "SECRET-VALUE-123";
        var errors = Parse(o =>
        {
            o["issueDate"] = secret;
            o["dueDate"] = secret;
            o[secret] = secret;
        });

        Assert.True(errors.Count >= 3);
        Assert.All(errors, e => Assert.DoesNotContain(secret, e.Message));
    }

    private static IReadOnlyList<DbnDocumentValidationError> Parse(Action<JsonObject> edit)
    {
        var (data, errors) = DbnCoreInvoiceJsonParser.Parse(CoreInvoiceTestData.InvoiceData(edit));
        if (errors.Count > 0)
        {
            Assert.Null(data);
        }

        return errors;
    }
}
