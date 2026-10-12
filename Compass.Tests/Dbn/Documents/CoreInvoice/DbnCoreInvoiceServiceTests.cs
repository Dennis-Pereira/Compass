using System.Text;
using System.Xml.Linq;
using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Documents.CoreInvoice;
using Compass.Dbn.Documents.Validation;
using Compass.Dbn.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static Compass.Tests.Dbn.Documents.CoreInvoice.CoreInvoiceTestData;

namespace Compass.Tests.Dbn.Documents.CoreInvoice;

public class DbnCoreInvoiceServiceTests
{
    private readonly CapturingLogger _logger = new();

    private DbnCoreInvoiceService CreateService() => new(_logger);

    [Fact]
    public async Task ValidInput_ProducesValidatedXml()
    {
        var result = await CreateService().BuildAsync(Request(), CancellationToken.None);

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Validation.Errors.Select(e => $"{e.Code} {e.Location}")));
        Assert.True(result.DocumentGenerated);
        Assert.True(result.Validation.IsValid);
        Assert.Equal("INVOICE-10004", result.InvoiceNumber);
        Assert.NotNull(result.Xml);
        Assert.Empty(DbnCoreInvoiceService.Validate(result.Xml!)); // independently re-validates
    }

    [Fact]
    public async Task Identifiers_AreTheSingleSourceSharedWithDiscovery()
    {
        var result = await CreateService().BuildAsync(Request(), CancellationToken.None);
        var root = XDocument.Parse(Encoding.UTF8.GetString(result.Xml!)).Root!;

        // The same objects discovery uses, and the literal values TASK-007's discovery tests look up in the SMP.
        Assert.Same(DbnProtocolIdentifiers.CoreInvoiceDocumentType, result.DocumentTypeIdentifier);
        Assert.Same(DbnProtocolIdentifiers.NoProcessIdentifier, result.ProcessIdentifier);
        Assert.Equal(DbnTestData.Document, result.DocumentTypeIdentifier);
        Assert.Equal(DbnTestData.NoProcess, result.ProcessIdentifier);

        // The document says what the envelope/SMP will say: CustomizationID = document type value, ProfileID = process.
        Assert.Equal(result.DocumentTypeIdentifier.Value, root.Element(Cbc + "CustomizationID")!.Value);
        Assert.Equal("bdx-docid-qns", result.DocumentTypeIdentifier.Scheme);
        Assert.Equal(result.ProcessIdentifier.Value, root.Element(Cbc + "ProfileID")!.Value);
        Assert.Null(result.ProcessIdentifier.Scheme);
    }

    [Fact]
    public async Task TotalMismatch_FailsClosed_WithoutXml()
    {
        var result = await CreateService().BuildAsync(Request(totalAmount: 176.51m), CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.False(result.DocumentGenerated);
        Assert.Null(result.Xml);
        Assert.Contains(result.Validation.Errors, e => e.Code == "INPUT_TOTAL_MISMATCH" && e.Layer == DbnDocumentValidationLayer.Input);
    }

    [Fact]
    public async Task TotalComparison_IsExactDecimal_IgnoringScale()
    {
        Assert.True((await CreateService().BuildAsync(Request(totalAmount: 176.5m), CancellationToken.None)).IsValid);
    }

    [Theory]
    [InlineData("", "USD", "INPUT_INVOICE_NUMBER_REQUIRED")]
    [InlineData("INV-1", "XYZ", "INPUT_CURRENCY_INVALID")]
    [InlineData("INV-1", "HRK", "INPUT_CURRENCY_INVALID")] // withdrawn ISO 4217 code still listed in the 1.0 .sch
    public async Task AuthoritativeValues_AreValidated(string invoiceNumber, string currency, string code)
    {
        var result = await CreateService().BuildAsync(Request(invoiceNumber: invoiceNumber, currency: currency), CancellationToken.None);

        Assert.Contains(result.Validation.Errors, e => e.Code == code);
        Assert.Null(result.Xml);
    }

    [Theory]
    [InlineData("MRU")]
    [InlineData("VES")]
    public async Task CurrentIsoCurrency_MissingFromThe10Schematron_ProducesAValidInvoice(string currency)
    {
        var result = await CreateService().BuildAsync(Request(currency: currency), CancellationToken.None);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ParticipantWithoutScheme_IsRejected()
    {
        var request = Request() with { ReceiverIdentifier = new DbnIdentifier(null, "9977554433221") };

        var result = await CreateService().BuildAsync(request, CancellationToken.None);

        Assert.Contains(result.Validation.Errors, e => e.Code == "INPUT_PARTICIPANT_IDENTIFIER_INVALID" && e.Location == "receiverIdentifier");
    }

    [Fact]
    public async Task Currency_IsAuthoritative_AndNormalisedToUpperCase()
    {
        var result = await CreateService().BuildAsync(Request(currency: "usd"), CancellationToken.None);
        var root = XDocument.Parse(Encoding.UTF8.GetString(result.Xml!)).Root!;

        Assert.Equal("USD", root.Element(Cbc + "DocumentCurrencyCode")!.Value);
    }

    [Theory]
    [InlineData("countryCode", "INPUT_COUNTRY_CODE_INVALID", "$.supplier.address.countryCode")]
    [InlineData("unitCode", "INPUT_UNIT_CODE_INVALID", "$.lines[0].unitCode")]
    [InlineData("paymentMeansCode", "INPUT_PAYMENT_MEANS_CODE_INVALID", "$.paymentMeans[0].code")]
    [InlineData("reasonCode", "INPUT_ALLOWANCE_CHARGE_REASON_CODE_INVALID", "$.allowanceCharges[1].reasonCode")]
    [InlineData("taxCategory", "INPUT_TAX_CATEGORY_INVALID", "$.tax.categoryId")]
    [InlineData("gtin", "INPUT_GTIN_INVALID", "$.lines[0].item.gtin")]
    public async Task InvalidCodes_AreReportedAtTheirJsonPath(string field, string code, string location)
    {
        var data = InvoiceData(o =>
        {
            switch (field)
            {
                case "countryCode": o["supplier"]!["address"]!["countryCode"] = "QQ"; break;
                case "unitCode": o["lines"]![0]!["unitCode"] = "NOPE"; break;
                case "paymentMeansCode": o["paymentMeans"]![0]!["code"] = "T"; break;
                case "reasonCode": o["allowanceCharges"]![1]!["reasonCode"] = "B999"; break;
                case "taxCategory": o["tax"]!["categoryId"] = "EXEMPT"; break;
                case "gtin": o["lines"]![0]!["item"]!["gtin"] = "4006381333932"; break;
            }
        });

        var result = await CreateService().BuildAsync(Request(data), CancellationToken.None);

        var error = Assert.Single(result.Validation.Errors);
        Assert.Equal((code, location), (error.Code, error.Location));
        Assert.Null(result.Xml);
    }

    [Fact]
    public async Task PositivePayable_WithoutDueDateOrTerms_IsRejected()
    {
        var data = InvoiceData(o =>
        {
            o.Remove("dueDate");
            o.Remove("paymentTerms");
        });

        var result = await CreateService().BuildAsync(Request(data), CancellationToken.None);

        Assert.Contains(result.Validation.Errors, e => e.Code == "INPUT_DUE_DATE_OR_PAYMENT_TERMS_REQUIRED");
    }

    [Fact]
    public async Task InputErrors_FromAllSources_AreReportedTogether()
    {
        var result = await CreateService().BuildAsync(Request(InvoiceData(o => o["unexpected"] = 1), currency: "XYZ"), CancellationToken.None);

        Assert.Contains(result.Validation.Errors, e => e.Code == "INPUT_CURRENCY_INVALID");
        Assert.Contains(result.Validation.Errors, e => e.Code == "INPUT_UNKNOWN_PROPERTY");
    }

    [Fact]
    public async Task Cancellation_IsHonoured()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => CreateService().BuildAsync(Request(), cts.Token));
    }

    [Fact]
    public async Task Logs_NeverContainInvoiceContentOrIdentifiers()
    {
        await CreateService().BuildAsync(Request(), CancellationToken.None);
        await CreateService().BuildAsync(Request(totalAmount: 1m), CancellationToken.None);

        var forbidden = new[] { "INVOICE-10004", "224466889", "9977554433221", "Gadgets", "ACME", "Willie", "<", "176.50" };
        Assert.Equal(2, _logger.Messages.Count);
        Assert.All(_logger.Messages, m => Assert.All(forbidden, f => Assert.DoesNotContain(f, m)));
    }

    // ---- The official DBNAlliance sample (unmodified) ----

    [Fact]
    public void OfficialSample_IsUblSchemaValid()
    {
        Assert.Empty(DbnCoreInvoiceSchemaValidator.Validate(File.ReadAllBytes(FixturePath("DBNA000005UBLInvoice.xml"))));
    }

    [Fact]
    public void OfficialSample_PassesThePublishedSchematronAssertions()
    {
        var errors = DbnCoreInvoiceService.Validate(File.ReadAllBytes(FixturePath("DBNA000005UBLInvoice.xml")));

        Assert.DoesNotContain(errors, e => e.Code.StartsWith("DBNA-SCH-", StringComparison.Ordinal));
    }

    [Fact]
    public void OfficialSample_FailsCoreInvoiceProfileV11_ExactlyAsDocumented()
    {
        // The sample predates Core Invoice Profile v1.1 and is kept unmodified; its findings are captured, not "fixed".
        var actual = DbnCoreInvoiceService.Validate(File.ReadAllBytes(FixturePath("DBNA000005UBLInvoice.xml")))
            .Select(e => $"{e.Layer} {e.Code} {e.Location}")
            .ToArray();

        Assert.True(ExpectedSampleFindings.SequenceEqual(actual), string.Join(Environment.NewLine, actual));
    }

    private static readonly string[] ExpectedSampleFindings =
    [
        "DbnProfile DBNA-CI-01 /Invoice/cac:LegalMonetaryTotal",                // no cbc:LineExtensionAmount
        "DbnProfile DBNA-CI-01 /Invoice/cac:LegalMonetaryTotal",                // no cbc:TaxExclusiveAmount
        "DbnProfile DBNA-CI-02 /Invoice/cac:AccountingCustomerParty/cac:Party", // no cac:PostalAddress
        "DbnProfile DBNA-CI-05 /Invoice",                                       // 32809.85 payable, no DueDate or PaymentTerms
        "DbnProfile DBNA-CI-07 /Invoice/cac:AllowanceCharge/cac:TaxCategory",   // TaxCategory without cbc:ID
        "DbnProfile DBNA-CI-08 /Invoice/cac:AllowanceCharge/cac:TaxCategory",   // TaxScheme without cbc:ID 'TAX'
        "DbnProfile DBNA-CI-13 /Invoice/cac:LegalMonetaryTotal"                 // 27.30 charge but no ChargeTotalAmount
    ];

    [Fact]
    public void AddDbn_RegistersTheCoreInvoiceService()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var provider = new ServiceCollection().AddLogging().AddDbn(configuration).BuildServiceProvider();

        Assert.IsType<DbnCoreInvoiceService>(provider.GetRequiredService<IDbnCoreInvoiceService>());
    }

    private sealed class CapturingLogger : ILogger<DbnCoreInvoiceService>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullLogger.Instance.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
