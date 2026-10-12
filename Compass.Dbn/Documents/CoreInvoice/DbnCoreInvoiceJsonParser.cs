using System.Globalization;
using System.Text.Json;
using System.Xml;
using Compass.Dbn.Documents.CoreInvoice.Models;
using Compass.Dbn.Documents.Validation;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// Parses the Core Invoice invoiceData contract into typed models. Property names are exact (camelCase, case-sensitive);
/// unknown or duplicate properties are rejected so misspellings never pass silently. Types are never coerced: numbers
/// must be JSON numbers representable as decimal, dates must be "yyyy-MM-dd", booleans must be JSON booleans.
/// All errors are collected (with JSON paths) rather than stopping at the first.
/// </summary>
internal static class DbnCoreInvoiceJsonParser
{
    private static readonly string[] RootProperties =
    [
        "issueDate", "dueDate", "note", "buyerReference", "orderReference", "supplier", "customer", "delivery",
        "paymentMeans", "paymentTerms", "allowanceCharges", "tax", "lines"
    ];

    private static readonly string[] PartyProperties = ["name", "address", "legalEntity", "contact"];
    private static readonly string[] AddressProperties = ["lines", "cityName", "postalZone", "countrySubentityCode", "countryCode"];
    private static readonly string[] AllowanceChargeProperties = ["chargeIndicator", "reasonCode", "reason", "multiplierFactorNumeric", "amount", "baseAmount"];

    public static (DbnCoreInvoiceData? Data, IReadOnlyList<DbnDocumentValidationError> Errors) Parse(JsonElement invoiceData)
    {
        var errors = new List<DbnDocumentValidationError>();
        if (invoiceData.ValueKind != JsonValueKind.Object)
        {
            errors.Add(Error("INPUT_NOT_OBJECT", "invoiceData must be a JSON object.", "$"));
            return (null, errors);
        }

        var root = new Reader(invoiceData, "$", RootProperties, errors);

        var data = new DbnCoreInvoiceData(
            root.RequiredDate("issueDate"),
            root.OptionalDate("dueDate"),
            root.OptionalText("note"),
            root.OptionalString("buyerReference"),
            root.OptionalObject("orderReference", ["id", "salesOrderId"], r => new DbnCoreInvoiceOrderReference(r.RequiredString("id"), r.OptionalString("salesOrderId"))),
            root.RequiredObject("supplier", PartyProperties, ReadParty) ?? Placeholder.Party,
            root.RequiredObject("customer", PartyProperties, ReadParty) ?? Placeholder.Party,
            root.OptionalObject("delivery", ["actualDeliveryDate", "address"], r => new DbnCoreInvoiceDelivery(
                r.OptionalDate("actualDeliveryDate"),
                r.OptionalObject("address", AddressProperties, ReadAddress))),
            root.ObjectArray("paymentMeans", ["code", "paymentId", "payeeAccount"], required: false, ReadPaymentMeans),
            root.StringArray("paymentTerms"),
            root.ObjectArray("allowanceCharges", AllowanceChargeProperties, required: false, ReadAllowanceCharge),
            root.OptionalObject("tax", ["taxAmount", "taxableAmount", "categoryId", "categorySchemeId", "percent", "exemptionReason"], r => new DbnCoreInvoiceTax(
                r.RequiredDecimal("taxAmount"),
                r.OptionalDecimal("taxableAmount"),
                r.RequiredString("categoryId"),
                r.OptionalString("categorySchemeId"),
                r.OptionalDecimal("percent"),
                r.OptionalText("exemptionReason"))),
            root.ObjectArray("lines", ["id", "note", "quantity", "unitCode", "lineExtensionAmount", "orderLineId", "allowanceCharges", "item", "price"], required: true, ReadLine));

        if (data.Lines.Count > 0)
        {
            foreach (var duplicate in data.Lines.GroupBy(l => l.Id, StringComparer.Ordinal).Where(g => g.Key.Length > 0 && g.Count() > 1))
            {
                errors.Add(Error("INPUT_DUPLICATE_LINE_ID", "Invoice line IDs must be unique.", "$.lines"));
            }
        }

        return errors.Count == 0 ? (data, errors) : (null, errors);
    }

    private static DbnCoreInvoiceParty ReadParty(Reader r) => new(
        r.RequiredString("name"),
        r.RequiredObject("address", AddressProperties, ReadAddress) ?? Placeholder.Address,
        r.OptionalObject("legalEntity", ["registrationName", "companyId", "companyIdSchemeId"], e => new DbnCoreInvoiceLegalEntity(
            e.RequiredString("registrationName"),
            e.RequiredString("companyId"),
            e.OptionalString("companyIdSchemeId"))),
        r.OptionalObject("contact", ["name", "telephone", "email"], c => new DbnCoreInvoiceContact(
            c.OptionalString("name"),
            c.OptionalString("telephone"),
            c.OptionalString("email"))));

    private static DbnCoreInvoiceAddress ReadAddress(Reader r) => new(
        r.StringArray("lines"),
        r.OptionalString("cityName"),
        r.OptionalString("postalZone"),
        r.OptionalString("countrySubentityCode"),
        r.RequiredString("countryCode"));

    private static DbnCoreInvoicePaymentMeans ReadPaymentMeans(Reader r)
    {
        var account = r.OptionalObject("payeeAccount", ["id", "name", "financialInstitutionBranchId"], a => ((string Id, string? Name, string Branch)?)(
            a.RequiredString("id"),
            a.OptionalString("name"),
            a.RequiredString("financialInstitutionBranchId")));

        return new DbnCoreInvoicePaymentMeans(r.RequiredString("code"), r.OptionalString("paymentId"), account?.Id, account?.Name, account?.Branch);
    }

    private static DbnCoreInvoiceAllowanceCharge ReadAllowanceCharge(Reader r) => new(
        r.RequiredBoolean("chargeIndicator"),
        r.OptionalString("reasonCode"),
        r.OptionalText("reason"),
        r.OptionalDecimal("multiplierFactorNumeric"),
        r.RequiredDecimal("amount"),
        r.OptionalDecimal("baseAmount"));

    private static DbnCoreInvoiceLine ReadLine(Reader r)
    {
        var price = r.RequiredObject("price", ["amount", "baseQuantity"], p => ((decimal Amount, decimal? BaseQuantity)?)(p.RequiredDecimal("amount"), p.OptionalDecimal("baseQuantity")));

        return new DbnCoreInvoiceLine(
            r.RequiredString("id"),
            r.OptionalText("note"),
            r.RequiredDecimal("quantity"),
            r.OptionalString("unitCode"),
            r.RequiredDecimal("lineExtensionAmount"),
            r.OptionalString("orderLineId"),
            r.ObjectArray("allowanceCharges", AllowanceChargeProperties, required: false, ReadAllowanceCharge),
            r.RequiredObject("item", ["name", "description", "buyersItemId", "sellersItemId", "gtin"], i => new DbnCoreInvoiceItem(
                i.RequiredString("name"),
                i.OptionalText("description"),
                i.OptionalString("buyersItemId"),
                i.OptionalString("sellersItemId"),
                i.OptionalString("gtin"))) ?? Placeholder.Item,
            price?.Amount ?? 0m,
            price?.BaseQuantity);
    }

    private static DbnDocumentValidationError Error(string code, string message, string path) =>
        new(DbnDocumentValidationLayer.Input, code, message, path);

    /// <summary>Stand-ins used only to keep constructing after an error; the parse result is discarded when errors exist.</summary>
    private static class Placeholder
    {
        public static readonly DbnCoreInvoiceAddress Address = new([], null, null, null, string.Empty);
        public static readonly DbnCoreInvoiceParty Party = new(string.Empty, Address, null, null);
        public static readonly DbnCoreInvoiceItem Item = new(string.Empty, null, null, null, null);
    }

    /// <summary>Reads one JSON object, reporting unknown and duplicate properties on construction.</summary>
    private sealed class Reader
    {
        private readonly JsonElement _element;
        private readonly string _path;
        private readonly List<DbnDocumentValidationError> _errors;

        public Reader(JsonElement element, string path, IReadOnlyCollection<string> allowed, List<DbnDocumentValidationError> errors)
        {
            _element = element;
            _path = path;
            _errors = errors;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!allowed.Contains(property.Name))
                {
                    _errors.Add(Error("INPUT_UNKNOWN_PROPERTY", "The property is not part of the Core Invoice invoiceData contract.", Child(property.Name)));
                }
                else if (!seen.Add(property.Name))
                {
                    _errors.Add(Error("INPUT_DUPLICATE_PROPERTY", "The property appears more than once.", Child(property.Name)));
                }
            }
        }

        public string RequiredString(string name) => ReadString(name, required: true, trim: true) ?? string.Empty;

        public string? OptionalString(string name) => ReadString(name, required: false, trim: true);

        /// <summary>Free text: kept exactly as supplied, but must not be empty or whitespace only.</summary>
        public string? OptionalText(string name) => ReadString(name, required: false, trim: false);

        public DateOnly RequiredDate(string name) => ReadDate(name, required: true) ?? default;

        public DateOnly? OptionalDate(string name) => ReadDate(name, required: false);

        public decimal RequiredDecimal(string name) => ReadDecimal(name, required: true) ?? 0m;

        public decimal? OptionalDecimal(string name) => ReadDecimal(name, required: false);

        public bool RequiredBoolean(string name)
        {
            if (!TryGet(name, required: true, out var value))
            {
                return false;
            }

            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }

            _errors.Add(Error("INPUT_INVALID_TYPE", "The value must be a JSON boolean.", Child(name)));
            return false;
        }

        public T? RequiredObject<T>(string name, IReadOnlyCollection<string> allowed, Func<Reader, T> read) =>
            ReadObject(name, allowed, required: true, read);

        public T? OptionalObject<T>(string name, IReadOnlyCollection<string> allowed, Func<Reader, T> read) =>
            ReadObject(name, allowed, required: false, read);

        public IReadOnlyList<T> ObjectArray<T>(string name, IReadOnlyCollection<string> allowed, bool required, Func<Reader, T> read)
        {
            if (!TryGet(name, required, out var value))
            {
                return [];
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                _errors.Add(Error("INPUT_INVALID_TYPE", "The value must be a JSON array.", Child(name)));
                return [];
            }

            if (required && value.GetArrayLength() == 0)
            {
                _errors.Add(Error("INPUT_REQUIRED", "At least one entry is required.", Child(name)));
                return [];
            }

            var items = new List<T>();
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                var path = $"{Child(name)}[{index++}]";
                if (item.ValueKind != JsonValueKind.Object)
                {
                    _errors.Add(Error("INPUT_INVALID_TYPE", "Each entry must be a JSON object.", path));
                    continue;
                }

                items.Add(read(new Reader(item, path, allowed, _errors)));
            }

            return items;
        }

        public IReadOnlyList<string> StringArray(string name)
        {
            if (!TryGet(name, required: false, out var value))
            {
                return [];
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                _errors.Add(Error("INPUT_INVALID_TYPE", "The value must be a JSON array of strings.", Child(name)));
                return [];
            }

            var items = new List<string>();
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                var path = $"{Child(name)}[{index++}]";
                if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                {
                    _errors.Add(Error("INPUT_INVALID_TYPE", "Each entry must be a non-empty JSON string.", path));
                    continue;
                }

                if (!IsXmlText(item.GetString()!))
                {
                    _errors.Add(Error("INPUT_INVALID_CHARACTERS", "The value contains characters that are not allowed in XML.", path));
                    continue;
                }

                items.Add(item.GetString()!.Trim());
            }

            return items;
        }

        private T? ReadObject<T>(string name, IReadOnlyCollection<string> allowed, bool required, Func<Reader, T> read)
        {
            if (!TryGet(name, required, out var value))
            {
                return default;
            }

            if (value.ValueKind != JsonValueKind.Object)
            {
                _errors.Add(Error("INPUT_INVALID_TYPE", "The value must be a JSON object.", Child(name)));
                return default;
            }

            return read(new Reader(value, Child(name), allowed, _errors));
        }

        private string? ReadString(string name, bool required, bool trim)
        {
            if (!TryGet(name, required, out var value))
            {
                return null;
            }

            if (value.ValueKind != JsonValueKind.String)
            {
                _errors.Add(Error("INPUT_INVALID_TYPE", "The value must be a JSON string.", Child(name)));
                return null;
            }

            var text = value.GetString()!;
            if (string.IsNullOrWhiteSpace(text))
            {
                _errors.Add(Error(required ? "INPUT_REQUIRED" : "INPUT_EMPTY", "The value must not be empty; omit the property instead.", Child(name)));
                return null;
            }

            if (!IsXmlText(text))
            {
                _errors.Add(Error("INPUT_INVALID_CHARACTERS", "The value contains characters that are not allowed in XML.", Child(name)));
                return null;
            }

            return trim ? text.Trim() : text;
        }

        private static bool IsXmlText(string text)
        {
            try
            {
                XmlConvert.VerifyXmlChars(text);
                return true;
            }
            catch (XmlException)
            {
                return false;
            }
        }

        private DateOnly? ReadDate(string name, bool required)
        {
            if (!TryGet(name, required, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.String
                && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                return date;
            }

            _errors.Add(Error("INPUT_INVALID_DATE", "The value must be a date in the form yyyy-MM-dd.", Child(name)));
            return null;
        }

        private decimal? ReadDecimal(string name, bool required)
        {
            if (!TryGet(name, required, out var value))
            {
                return null;
            }

            // JSON numbers only (never strings); values outside decimal's exact range are rejected, not rounded.
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
            {
                return number;
            }

            _errors.Add(Error("INPUT_INVALID_NUMBER", "The value must be a JSON number representable as a decimal.", Child(name)));
            return null;
        }

        private bool TryGet(string name, bool required, out JsonElement value)
        {
            if (_element.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null)
            {
                return true;
            }

            if (required)
            {
                _errors.Add(Error("INPUT_REQUIRED", "The property is required.", Child(name)));
            }

            return false;
        }

        private string Child(string name) => $"{_path}.{name}";
    }
}
