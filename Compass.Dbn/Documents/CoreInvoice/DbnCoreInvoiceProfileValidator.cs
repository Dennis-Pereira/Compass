using System.Globalization;
using System.Xml.Linq;
using Compass.Dbn.Discovery;
using Compass.Dbn.Documents.Validation;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// DBNAlliance Core Invoice profile rules, implemented natively (no Schematron/XSLT runtime). Two rule families:
/// <list type="bullet">
/// <item>DBNA-SCH-01..09: the nine assertions of the published "DBNA Core Invoice Profile 1.0 Minimum.sch", with the
/// same contexts; code comparisons are case-insensitive as Core Invoice Profile v1.1 §5.1 requires (the .sch is
/// case-sensitive). SCH-04/SCH-05 check the current ISO 4217 / ISO 3166-1 lists the profile names, not the stale
/// copies embedded in the .sch; the X12 assertions use the .sch values (see DbnCoreInvoiceCodeLists).</item>
/// <item>DBNA-CI-01..13: normative rules of Core Invoice Profile v1.1 §4.2/§5 that the published Schematron does not
/// cover (presence/cardinality, party data, currencies, tax structure, GTIN, LegalMonetaryTotal arithmetic).</item>
/// </list>
/// Locations are element paths; messages never contain document values.
/// </summary>
internal static class DbnCoreInvoiceProfileValidator
{
    private static readonly XNamespace Cac = DbnCoreInvoiceNamespaces.Cac;
    private static readonly XNamespace Cbc = DbnCoreInvoiceNamespaces.Cbc;

    public static IReadOnlyList<DbnDocumentValidationError> Validate(XDocument document)
    {
        var errors = new List<DbnDocumentValidationError>();
        var root = document.Root;
        if (root is null || root.Name != DbnCoreInvoiceNamespaces.Invoice + "Invoice")
        {
            errors.Add(Error("DBNA-CI-01", "The root element must be the UBL 2.3 Invoice.", "/"));
            return errors;
        }

        ApplySchematronRules(root, errors);
        ApplyPresenceRules(root, errors);
        ApplyPartyRules(root, errors);
        ApplyAddressRules(root, errors);
        ApplyCurrencyRules(root, errors);
        ApplyPaymentRules(root, errors);
        ApplyTaxRules(root, errors);
        ApplyLineRules(root, errors);
        ApplyTotalsRules(root, errors);
        return errors;
    }

    private static void ApplySchematronRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        // Contexts mirror the .sch exactly (e.g. "cbc:UBLVersionID[1]" = first such element anywhere).
        ExactValue(root, "UBLVersionID", DbnProtocolIdentifiers.UblVersion, "DBNA-SCH-01", "cbc:UBLVersionID must equal '2.3'.", errors);
        ExactValue(root, "ProfileID", DbnProtocolIdentifiers.NoProcess, "DBNA-SCH-02", "cbc:ProfileID must equal 'bdx:noprocess'.", errors);
        ExactValue(root, "CustomizationID", DbnProtocolIdentifiers.CoreInvoiceCustomizationId, "DBNA-SCH-03", "cbc:CustomizationID must equal the Core Invoice customization identifier.", errors);

        var currency = root.Descendants(Cbc + "DocumentCurrencyCode").FirstOrDefault();
        if (currency is not null && !DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, currency.Value))
        {
            errors.Add(Error("DBNA-SCH-04", "cbc:DocumentCurrencyCode must be an ISO 4217 currency code.", currency));
        }

        foreach (var code in root.Descendants(Cbc + "IdentificationCode").Where(e => e.Parent?.Name == Cac + "Country"))
        {
            CodeListValue(code, code.Value, DbnCoreInvoiceCodeLists.Countries, "DBNA-SCH-05", "cac:Country/cbc:IdentificationCode must be an ISO 3166 alpha-2 country code.", errors);
        }

        foreach (var quantity in root.Descendants(Cbc + "InvoicedQuantity"))
        {
            if (quantity.Attribute("unitCode") is { } unitCode)
            {
                CodeListValue(quantity, unitCode.Value, DbnCoreInvoiceCodeLists.UnitsOfMeasure, "DBNA-SCH-06", "cbc:InvoicedQuantity/@unitCode must be an X12 Unit of Measure code.", errors);
            }
        }

        foreach (var code in root.Descendants(Cbc + "PaymentMeansCode"))
        {
            CodeListValue(code, code.Value, DbnCoreInvoiceCodeLists.PaymentMeans, "DBNA-SCH-07", "cbc:PaymentMeansCode must be an X12 Payment Method Type code.", errors);
        }

        foreach (var code in root.Descendants(Cbc + "AllowanceChargeReasonCode"))
        {
            CodeListValue(code, code.Value, DbnCoreInvoiceCodeLists.AllowanceChargeReasons, "DBNA-SCH-08", "cbc:AllowanceChargeReasonCode must be an X12 Special Charges or Allowance code.", errors);
        }

        foreach (var code in root.Descendants(Cbc + "TaxTypeCode"))
        {
            CodeListValue(code, code.Value, DbnCoreInvoiceCodeLists.TaxTypes, "DBNA-SCH-09", "cbc:TaxTypeCode must be an X12 Tax Type code.", errors);
        }
    }

    /// <summary>DBNA-CI-01: elements the profile makes mandatory (1..1 / 1..n) beyond what the UBL schema requires.</summary>
    private static void ApplyPresenceRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        foreach (var name in new[] { "UBLVersionID", "CustomizationID", "ProfileID", "ID", "IssueDate", "DocumentCurrencyCode" })
        {
            RequireOne(root, Cbc + name, errors);
        }

        RequireOne(root, Cac + "AccountingSupplierParty", errors);
        RequireOne(root, Cac + "AccountingCustomerParty", errors);
        RequireAtMostOne(root, Cac + "TaxTotal", errors);

        if (RequireOne(root, Cac + "LegalMonetaryTotal", errors) is { } totals)
        {
            foreach (var name in new[] { "LineExtensionAmount", "TaxExclusiveAmount", "TaxInclusiveAmount", "PayableAmount" })
            {
                RequireOne(totals, Cbc + name, errors);
            }
        }

        if (!root.Elements(Cac + "InvoiceLine").Any())
        {
            errors.Add(Error("DBNA-CI-01", "At least one cac:InvoiceLine is required.", root));
        }
    }

    /// <summary>DBNA-CI-02: when a supplier/customer cac:Party is present it carries exactly one identified electronic address, one name and a postal address.</summary>
    private static void ApplyPartyRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        foreach (var role in new[] { "AccountingSupplierParty", "AccountingCustomerParty" })
        {
            foreach (var party in root.Elements(Cac + role).Elements(Cac + "Party"))
            {
                var identifications = party.Elements(Cac + "PartyIdentification").ToList();
                if (identifications.Count != 1)
                {
                    errors.Add(Error("DBNA-CI-02", "cac:Party must contain exactly one cac:PartyIdentification.", party));
                }

                foreach (var identification in identifications)
                {
                    var id = identification.Element(Cbc + "ID");
                    if (IsBlank(id) || string.IsNullOrWhiteSpace(id!.Attribute("schemeID")?.Value))
                    {
                        errors.Add(Error("DBNA-CI-02", "cac:PartyIdentification/cbc:ID and its @schemeID are required.", identification));
                    }
                }

                var names = party.Elements(Cac + "PartyName").ToList();
                if (names.Count != 1 || IsBlank(names[0].Element(Cbc + "Name")))
                {
                    errors.Add(Error("DBNA-CI-02", "cac:Party must contain exactly one cac:PartyName with cbc:Name.", party));
                }

                if (party.Elements(Cac + "PostalAddress").Count() != 1)
                {
                    errors.Add(Error("DBNA-CI-02", "cac:Party must contain exactly one cac:PostalAddress.", party));
                }

                var legalEntities = party.Elements(Cac + "PartyLegalEntity").ToList();
                if (legalEntities.Count > 1)
                {
                    errors.Add(Error("DBNA-CI-02", "cac:Party may contain at most one cac:PartyLegalEntity.", party));
                }

                foreach (var legal in legalEntities.Where(l => IsBlank(l.Element(Cbc + "RegistrationName")) || IsBlank(l.Element(Cbc + "CompanyID"))))
                {
                    errors.Add(Error("DBNA-CI-02", "cac:PartyLegalEntity requires cbc:RegistrationName and cbc:CompanyID.", legal));
                }
            }
        }
    }

    /// <summary>DBNA-CI-03: every party postal address and delivery address states its country.</summary>
    private static void ApplyAddressRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        var addresses = root.Descendants(Cac + "PostalAddress")
            .Concat(root.Elements(Cac + "Delivery").Elements(Cac + "DeliveryLocation").Elements(Cac + "Address"));

        foreach (var address in addresses)
        {
            var countries = address.Elements(Cac + "Country").ToList();
            if (countries.Count != 1 || IsBlank(countries[0].Element(Cbc + "IdentificationCode")))
            {
                errors.Add(Error("DBNA-CI-03", "The address requires exactly one cac:Country with cbc:IdentificationCode.", address));
            }
        }
    }

    /// <summary>DBNA-CI-04: every amount is in an ISO 4217 currency, and that currency is the document currency.</summary>
    private static void ApplyCurrencyRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        var documentCurrency = root.Element(Cbc + "DocumentCurrencyCode")?.Value.Trim();
        foreach (var element in root.Descendants().Where(e => e.Attribute("currencyID") is not null))
        {
            var currencyId = element.Attribute("currencyID")!.Value;
            if (!DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.Currencies, currencyId))
            {
                errors.Add(Error("DBNA-CI-04", "@currencyID must be an ISO 4217 currency code.", element));
            }
            else if (documentCurrency is not null && !string.Equals(currencyId.Trim(), documentCurrency, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(Error("DBNA-CI-04", "@currencyID must equal cbc:DocumentCurrencyCode.", element));
            }
        }
    }

    /// <summary>DBNA-CI-05 (payable amount needs a due date or payment terms) and DBNA-CI-12 (payee account structure).</summary>
    private static void ApplyPaymentRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        var payable = ParseAmount(root.Element(Cac + "LegalMonetaryTotal")?.Element(Cbc + "PayableAmount"));
        if (payable > 0 && root.Element(Cbc + "DueDate") is null && !root.Elements(Cac + "PaymentTerms").Any())
        {
            errors.Add(Error("DBNA-CI-05", "When the payable amount is positive, cbc:DueDate or cac:PaymentTerms must exist.", root));
        }

        foreach (var account in root.Elements(Cac + "PaymentMeans").Elements(Cac + "PayeeFinancialAccount"))
        {
            if (IsBlank(account.Element(Cbc + "ID")) || IsBlank(account.Element(Cac + "FinancialInstitutionBranch")?.Element(Cbc + "ID")))
            {
                errors.Add(Error("DBNA-CI-12", "cac:PayeeFinancialAccount requires cbc:ID and cac:FinancialInstitutionBranch/cbc:ID.", account));
            }
        }
    }

    /// <summary>
    /// DBNA-CI-06 (document TaxTotal has exactly one TaxSubtotal whose amount equals the total), DBNA-CI-07 (every tax
    /// category ID is an X12 Tax Type code; line-level IDs carry @schemeID) and DBNA-CI-08 (TaxScheme/ID is "TAX").
    /// </summary>
    private static void ApplyTaxRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        foreach (var taxTotal in root.Elements(Cac + "TaxTotal"))
        {
            var subtotals = taxTotal.Elements(Cac + "TaxSubtotal").ToList();
            if (subtotals.Count != 1)
            {
                errors.Add(Error("DBNA-CI-06", "The document cac:TaxTotal must contain exactly one cac:TaxSubtotal.", taxTotal));
            }
            else if (subtotals[0].Element(Cac + "TaxCategory") is null)
            {
                errors.Add(Error("DBNA-CI-06", "cac:TaxSubtotal requires cac:TaxCategory.", subtotals[0]));
            }
            else if (ParseAmount(taxTotal.Element(Cbc + "TaxAmount")) is { } total
                && ParseAmount(subtotals[0].Element(Cbc + "TaxAmount")) is { } subtotal
                && total != subtotal)
            {
                errors.Add(Error("DBNA-CI-06", "cac:TaxTotal/cbc:TaxAmount must equal its cac:TaxSubtotal/cbc:TaxAmount.", taxTotal));
            }
        }

        foreach (var category in root.Descendants(Cac + "TaxCategory"))
        {
            var id = category.Element(Cbc + "ID");
            if (IsBlank(id))
            {
                errors.Add(Error("DBNA-CI-07", "cac:TaxCategory requires cbc:ID.", category));
            }
            else if (!DbnCoreInvoiceCodeLists.Contains(DbnCoreInvoiceCodeLists.TaxTypes, id!.Value))
            {
                // The profile also allows the X12 Exempt codes, but DBNAlliance publishes no such list: fail closed.
                errors.Add(Error("DBNA-CI-07", "cac:TaxCategory/cbc:ID must be an X12 Tax Type code (the X12 Exempt list is not available).", id));
            }
            else if (category.Ancestors(Cac + "InvoiceLine").Any() && string.IsNullOrWhiteSpace(id.Attribute("schemeID")?.Value))
            {
                errors.Add(Error("DBNA-CI-07", "An invoice line cac:TaxCategory/cbc:ID requires @schemeID.", id));
            }

            var schemeId = category.Element(Cac + "TaxScheme")?.Element(Cbc + "ID");
            if (IsBlank(schemeId) || !string.Equals(schemeId!.Value.Trim(), "TAX", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(Error("DBNA-CI-08", "cac:TaxCategory requires cac:TaxScheme/cbc:ID equal to 'TAX'.", category));
            }
        }
    }

    /// <summary>DBNA-CI-09 (line content), DBNA-CI-10 (unique line IDs) and DBNA-CI-11 (GTIN item identification).</summary>
    private static void ApplyLineRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in root.Elements(Cac + "InvoiceLine"))
        {
            var id = line.Element(Cbc + "ID");
            if (!IsBlank(id) && !seen.Add(id!.Value.Trim()))
            {
                errors.Add(Error("DBNA-CI-10", "cac:InvoiceLine/cbc:ID must be unique within the invoice.", id));
            }

            if (IsBlank(id)
                || line.Element(Cbc + "InvoicedQuantity") is null
                || line.Element(Cbc + "LineExtensionAmount") is null
                || IsBlank(line.Element(Cac + "Item")?.Element(Cbc + "Name"))
                || line.Element(Cac + "Price")?.Element(Cbc + "PriceAmount") is null)
            {
                errors.Add(Error("DBNA-CI-09", "cac:InvoiceLine requires cbc:ID, cbc:InvoicedQuantity, cbc:LineExtensionAmount, cac:Item/cbc:Name and cac:Price/cbc:PriceAmount.", line));
            }

            foreach (var standardId in line.Elements(Cac + "Item").Elements(Cac + "StandardItemIdentification").Elements(Cbc + "ID"))
            {
                if (!string.Equals(standardId.Attribute("schemeID")?.Value.Trim(), "GTIN", StringComparison.OrdinalIgnoreCase)
                    || !DbnGtin.IsValid(standardId.Value.Trim()))
                {
                    errors.Add(Error("DBNA-CI-11", "cac:StandardItemIdentification/cbc:ID must be a valid GTIN with @schemeID 'GTIN'.", standardId));
                }
            }
        }
    }

    /// <summary>
    /// DBNA-CI-13: LegalMonetaryTotal arithmetic per the profile's element definitions. Skipped for any amount that is
    /// missing or not a decimal (those are reported by DBNA-CI-01 or the XSD layer).
    /// </summary>
    private static void ApplyTotalsRules(XElement root, List<DbnDocumentValidationError> errors)
    {
        var totals = root.Element(Cac + "LegalMonetaryTotal");
        if (totals is null)
        {
            return;
        }

        var lineAmounts = root.Elements(Cac + "InvoiceLine").Select(l => ParseAmount(l.Element(Cbc + "LineExtensionAmount"))).ToList();
        var documentAllowanceCharges = root.Elements(Cac + "AllowanceCharge")
            .Select(a => (Charge: IsTrue(a.Element(Cbc + "ChargeIndicator")), Amount: ParseAmount(a.Element(Cbc + "Amount"))))
            .ToList();

        var lineExtension = ParseAmount(totals.Element(Cbc + "LineExtensionAmount"));
        var allowanceTotal = ParseAmount(totals.Element(Cbc + "AllowanceTotalAmount"));
        var chargeTotal = ParseAmount(totals.Element(Cbc + "ChargeTotalAmount"));
        var taxExclusive = ParseAmount(totals.Element(Cbc + "TaxExclusiveAmount"));
        var taxInclusive = ParseAmount(totals.Element(Cbc + "TaxInclusiveAmount"));
        var payable = ParseAmount(totals.Element(Cbc + "PayableAmount"));
        var taxAmount = root.Element(Cac + "TaxTotal") is { } taxTotal ? ParseAmount(taxTotal.Element(Cbc + "TaxAmount")) : 0m;

        if (lineExtension is { } extension && lineAmounts.All(a => a is not null) && extension != lineAmounts.Sum(a => a!.Value))
        {
            errors.Add(Error("DBNA-CI-13", "cbc:LineExtensionAmount must equal the sum of the invoice line net amounts.", totals));
        }

        CheckAllowanceChargeTotal(totals, "AllowanceTotalAmount", allowanceTotal, documentAllowanceCharges.Where(a => !a.Charge).Select(a => a.Amount).ToList(), "allowances", errors);
        CheckAllowanceChargeTotal(totals, "ChargeTotalAmount", chargeTotal, documentAllowanceCharges.Where(a => a.Charge).Select(a => a.Amount).ToList(), "charges", errors);

        if (lineExtension is not null && taxExclusive is not null
            && taxExclusive != lineExtension - (allowanceTotal ?? 0m) + (chargeTotal ?? 0m))
        {
            errors.Add(Error("DBNA-CI-13", "cbc:TaxExclusiveAmount must equal LineExtensionAmount - AllowanceTotalAmount + ChargeTotalAmount.", totals));
        }

        if (taxExclusive is not null && taxInclusive is not null && taxAmount is not null && taxInclusive != taxExclusive + taxAmount)
        {
            errors.Add(Error("DBNA-CI-13", "cbc:TaxInclusiveAmount must equal TaxExclusiveAmount + TaxTotal/TaxAmount.", totals));
        }

        if (taxInclusive is not null && payable is not null && payable != taxInclusive)
        {
            errors.Add(Error("DBNA-CI-13", "cbc:PayableAmount must equal TaxInclusiveAmount.", totals));
        }
    }

    private static void CheckAllowanceChargeTotal(XElement totals, string name, decimal? stated, List<decimal?> amounts, string kind, List<DbnDocumentValidationError> errors)
    {
        if (amounts.Any(a => a is null))
        {
            return;
        }

        var sum = amounts.Sum(a => a!.Value);
        if ((stated is null && amounts.Count > 0) || (stated is not null && stated != sum))
        {
            errors.Add(Error("DBNA-CI-13", $"cbc:{name} must be present and equal the sum of document-level {kind}.", totals));
        }
    }

    private static void ExactValue(XElement root, string name, string expected, string rule, string message, List<DbnDocumentValidationError> errors)
    {
        var element = root.Descendants(Cbc + name).FirstOrDefault();
        if (element is not null && element.Value != expected)
        {
            errors.Add(Error(rule, message, element));
        }
    }

    private static void CodeListValue(XElement element, string value, IReadOnlySet<string> list, string rule, string message, List<DbnDocumentValidationError> errors)
    {
        if (!DbnCoreInvoiceCodeLists.Contains(list, value))
        {
            errors.Add(Error(rule, message, element));
        }
    }

    private static XElement? RequireOne(XElement parent, XName name, List<DbnDocumentValidationError> errors)
    {
        var matches = parent.Elements(name).ToList();
        if (matches.Count == 1 && !(name.Namespace == Cbc && IsBlank(matches[0])))
        {
            return matches[0];
        }

        errors.Add(Error("DBNA-CI-01", $"Exactly one non-empty {Prefixed(name)} is required.", parent));
        return null;
    }

    private static void RequireAtMostOne(XElement parent, XName name, List<DbnDocumentValidationError> errors)
    {
        if (parent.Elements(name).Count() > 1)
        {
            errors.Add(Error("DBNA-CI-01", $"At most one {Prefixed(name)} is allowed.", parent));
        }
    }

    private static bool IsBlank(XElement? element) => element is null || string.IsNullOrWhiteSpace(element.Value);

    private static bool IsTrue(XElement? element) => element?.Value.Trim() is "true" or "1";

    private static decimal? ParseAmount(XElement? element) =>
        element is not null && decimal.TryParse(element.Value.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static DbnDocumentValidationError Error(string rule, string message, XElement element) => Error(rule, message, PathOf(element));

    private static DbnDocumentValidationError Error(string rule, string message, string location) =>
        new(DbnDocumentValidationLayer.DbnProfile, rule, message, location);

    /// <summary>Positional element path such as /Invoice/cac:InvoiceLine[2]/cbc:ID (names only, never values).</summary>
    private static string PathOf(XElement element)
    {
        var segments = new Stack<string>();
        for (var current = element; current is not null; current = current.Parent)
        {
            var segment = Prefixed(current.Name);
            if (current.Parent is { } parent)
            {
                var siblings = parent.Elements(current.Name).ToList();
                if (siblings.Count > 1)
                {
                    segment += $"[{siblings.IndexOf(current) + 1}]";
                }
            }

            segments.Push(segment);
        }

        return "/" + string.Join("/", segments);
    }

    private static string Prefixed(XName name) =>
        name.Namespace == Cac ? $"cac:{name.LocalName}"
        : name.Namespace == Cbc ? $"cbc:{name.LocalName}"
        : name.LocalName;
}
