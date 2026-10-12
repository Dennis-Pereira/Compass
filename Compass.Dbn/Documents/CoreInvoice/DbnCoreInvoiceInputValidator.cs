using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Documents.CoreInvoice.Models;
using Compass.Dbn.Documents.Validation;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// Semantic checks on the authoritative Compass values and the parsed invoiceData, before any XML is produced. Errors
/// point at JSON paths (or at the authoritative field) so callers can correct their input. The profile validator
/// re-checks the generated XML independently; this layer exists to fail early with input-level locations.
/// </summary>
internal static class DbnCoreInvoiceInputValidator
{
    public static IReadOnlyList<DbnDocumentValidationError> Validate(DbnCoreInvoiceBuildRequest request)
    {
        var errors = new List<DbnDocumentValidationError>();

        if (string.IsNullOrWhiteSpace(request.InvoiceNumber))
        {
            errors.Add(Error("INPUT_INVOICE_NUMBER_REQUIRED", "The invoice number is required.", "invoiceNumber"));
        }

        if (!DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, request.Currency))
        {
            errors.Add(Error("INPUT_CURRENCY_INVALID", "The currency must be an ISO 4217 code from the DBN code list.", "currency"));
        }

        ValidateParticipant(request.SenderIdentifier, "senderIdentifier", errors);
        ValidateParticipant(request.ReceiverIdentifier, "receiverIdentifier", errors);
        return errors;
    }

    public static IReadOnlyList<DbnDocumentValidationError> Validate(DbnCoreInvoiceBuildRequest request, DbnCoreInvoiceData data, DbnCoreInvoiceTotals totals)
    {
        var errors = new List<DbnDocumentValidationError>();

        ValidateParty(data.Supplier, "$.supplier", errors);
        ValidateParty(data.Customer, "$.customer", errors);
        if (data.Delivery?.Address is { } deliveryAddress)
        {
            ValidateCountry(deliveryAddress.CountryCode, "$.delivery.address.countryCode", errors);
        }

        for (var i = 0; i < data.PaymentMeans.Count; i++)
        {
            if (!DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.PaymentMeans, data.PaymentMeans[i].Code))
            {
                errors.Add(Error("INPUT_PAYMENT_MEANS_CODE_INVALID", "The payment means code must be from the X12 Payment Method Type list.", $"$.paymentMeans[{i}].code"));
            }
        }

        ValidateAllowanceCharges(data.AllowanceCharges, "$.allowanceCharges", errors);

        if (data.Tax is { } tax && !DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.TaxTypes, tax.CategoryId))
        {
            // The profile also allows the X12 Exempt list, which DBNAlliance has not published; fail closed.
            errors.Add(Error("INPUT_TAX_CATEGORY_INVALID", "The tax category must be from the X12 Tax Type list (the X12 Exempt list is not available).", "$.tax.categoryId"));
        }

        for (var i = 0; i < data.Lines.Count; i++)
        {
            var line = data.Lines[i];
            var path = $"$.lines[{i}]";
            if (line.UnitCode is not null && !DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.UnitsOfMeasure, line.UnitCode))
            {
                errors.Add(Error("INPUT_UNIT_CODE_INVALID", "The unit code must be from the X12 Unit of Measure list.", $"{path}.unitCode"));
            }

            if (line.Item.Gtin is not null && !DbnGtin.IsValid(line.Item.Gtin))
            {
                errors.Add(Error("INPUT_GTIN_INVALID", "The GTIN must be 8, 12, 13 or 14 digits with a valid check digit.", $"{path}.item.gtin"));
            }

            ValidateAllowanceCharges(line.AllowanceCharges, $"{path}.allowanceCharges", errors);
        }

        if (totals.PayableAmount != request.TotalAmount)
        {
            errors.Add(Error("INPUT_TOTAL_MISMATCH", "The payable amount calculated from invoiceData does not equal the invoice total amount.", "totalAmount"));
        }

        if (totals.PayableAmount > 0 && data.DueDate is null && data.PaymentTerms.Count == 0)
        {
            errors.Add(Error("INPUT_DUE_DATE_OR_PAYMENT_TERMS_REQUIRED", "A due date or payment terms are required when an amount is payable.", "$.dueDate"));
        }

        return errors;
    }

    private static void ValidateParticipant(DbnIdentifier? identifier, string location, List<DbnDocumentValidationError> errors)
    {
        if (identifier?.Scheme is null || identifier.Value.Length == 0)
        {
            errors.Add(Error("INPUT_PARTICIPANT_IDENTIFIER_INVALID", "The participant identifier must have a scheme and a value.", location));
        }
    }

    private static void ValidateParty(DbnCoreInvoiceParty party, string path, List<DbnDocumentValidationError> errors) =>
        ValidateCountry(party.Address.CountryCode, $"{path}.address.countryCode", errors);

    private static void ValidateCountry(string code, string location, List<DbnDocumentValidationError> errors)
    {
        if (!DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Countries, code))
        {
            errors.Add(Error("INPUT_COUNTRY_CODE_INVALID", "The country code must be an ISO 3166 alpha-2 code from the DBN code list.", location));
        }
    }

    private static void ValidateAllowanceCharges(IReadOnlyList<DbnCoreInvoiceAllowanceCharge> items, string path, List<DbnDocumentValidationError> errors)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].ReasonCode is { } code && !DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.AllowanceChargeReasons, code))
            {
                errors.Add(Error("INPUT_ALLOWANCE_CHARGE_REASON_CODE_INVALID", "The reason code must be from the X12 Special Charges or Allowance list.", $"{path}[{i}].reasonCode"));
            }
        }
    }

    private static DbnDocumentValidationError Error(string code, string message, string location) =>
        new(DbnDocumentValidationLayer.Input, code, message, location);
}
