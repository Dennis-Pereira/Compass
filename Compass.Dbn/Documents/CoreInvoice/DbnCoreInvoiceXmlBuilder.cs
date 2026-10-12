using System.Globalization;
using System.Text;
using System.Xml;
using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Models;
using Compass.Dbn.Documents.CoreInvoice.Models;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// Writes a UBL 2.3 Invoice following the element order of the OASIS UBL 2.3 schema and the Core Invoice Profile v1.1
/// data model. XmlWriter performs all escaping; only the Invoice, cac and cbc namespaces are declared and no
/// xsi:schemaLocation is emitted. Output is UTF-8 without a BOM.
/// </summary>
internal sealed class DbnCoreInvoiceXmlBuilder
{
    private static readonly string Cac = DbnCoreInvoiceNamespaces.Cac.NamespaceName;
    private static readonly string Cbc = DbnCoreInvoiceNamespaces.Cbc.NamespaceName;

    private readonly XmlWriter _writer;
    private readonly string _currency;

    private DbnCoreInvoiceXmlBuilder(XmlWriter writer, string currency)
    {
        _writer = writer;
        _currency = currency;
    }

    public static byte[] Build(DbnCoreInvoiceBuildRequest request, DbnCoreInvoiceData data, DbnCoreInvoiceTotals totals)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            CheckCharacters = true,
            NewLineHandling = NewLineHandling.Entitize
        };

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            new DbnCoreInvoiceXmlBuilder(writer, request.Currency.Trim().ToUpperInvariant()).WriteInvoice(request, data, totals);
        }

        return stream.ToArray();
    }

    private void WriteInvoice(DbnCoreInvoiceBuildRequest request, DbnCoreInvoiceData data, DbnCoreInvoiceTotals totals)
    {
        _writer.WriteStartDocument();
        _writer.WriteStartElement("Invoice", DbnCoreInvoiceNamespaces.Invoice.NamespaceName);
        _writer.WriteAttributeString("xmlns", "cac", null, Cac);
        _writer.WriteAttributeString("xmlns", "cbc", null, Cbc);

        Text("UBLVersionID", DbnProtocolIdentifiers.UblVersion);
        Text("CustomizationID", DbnProtocolIdentifiers.CoreInvoiceCustomizationId);
        Text("ProfileID", DbnProtocolIdentifiers.NoProcess);
        Text("ID", request.InvoiceNumber.Trim());
        Date("IssueDate", data.IssueDate);
        Date("DueDate", data.DueDate);
        Text("Note", data.Note);
        Text("DocumentCurrencyCode", _currency);
        Text("BuyerReference", data.BuyerReference);

        if (data.OrderReference is { } order)
        {
            Start("OrderReference");
            Text("ID", order.Id);
            Text("SalesOrderID", order.SalesOrderId);
            End();
        }

        Start("AccountingSupplierParty");
        WriteParty(request.SenderIdentifier, data.Supplier);
        End();

        Start("AccountingCustomerParty");
        WriteParty(request.ReceiverIdentifier, data.Customer);
        End();

        if (data.Delivery is { } delivery)
        {
            Start("Delivery");
            Date("ActualDeliveryDate", delivery.ActualDeliveryDate);
            if (delivery.Address is { } address)
            {
                Start("DeliveryLocation");
                WriteAddress("Address", address);
                End();
            }

            End();
        }

        foreach (var means in data.PaymentMeans)
        {
            Start("PaymentMeans");
            Text("PaymentMeansCode", means.Code);
            Text("PaymentID", means.PaymentId);
            if (means.PayeeAccountId is not null)
            {
                Start("PayeeFinancialAccount");
                Text("ID", means.PayeeAccountId);
                Text("Name", means.PayeeAccountName);
                Start("FinancialInstitutionBranch");
                Text("ID", means.FinancialInstitutionBranchId);
                End();
                End();
            }

            End();
        }

        foreach (var note in data.PaymentTerms)
        {
            Start("PaymentTerms");
            Text("Note", note);
            End();
        }

        foreach (var allowanceCharge in data.AllowanceCharges)
        {
            WriteAllowanceCharge(allowanceCharge);
        }

        if (data.Tax is { } tax)
        {
            Start("TaxTotal");
            Amount("TaxAmount", tax.TaxAmount);
            Start("TaxSubtotal");
            Amount("TaxableAmount", tax.TaxableAmount);
            Amount("TaxAmount", tax.TaxAmount);
            Start("TaxCategory");
            Identifier("ID", tax.CategoryId, tax.CategorySchemeId);
            Number("Percent", tax.Percent);
            Text("TaxExemptionReason", tax.ExemptionReason);
            Start("TaxScheme");
            Text("ID", "TAX");
            End();
            End();
            End();
            End();
        }

        Start("LegalMonetaryTotal");
        Amount("LineExtensionAmount", totals.LineExtensionAmount);
        Amount("TaxExclusiveAmount", totals.TaxExclusiveAmount);
        Amount("TaxInclusiveAmount", totals.TaxInclusiveAmount);
        Amount("AllowanceTotalAmount", totals.AllowanceTotalAmount);
        Amount("ChargeTotalAmount", totals.ChargeTotalAmount);
        Amount("PayableAmount", totals.PayableAmount);
        End();

        foreach (var line in data.Lines)
        {
            WriteLine(line);
        }

        _writer.WriteEndElement();
        _writer.WriteEndDocument();
    }

    private void WriteParty(DbnIdentifier identifier, DbnCoreInvoiceParty party)
    {
        Start("Party");

        // Core Invoice Profile v1.1: the party's electronic address is PartyIdentification/ID with @schemeID (both 1..1).
        Start("PartyIdentification");
        Identifier("ID", identifier.Value, identifier.Scheme);
        End();

        Start("PartyName");
        Text("Name", party.Name);
        End();

        WriteAddress("PostalAddress", party.Address);

        if (party.LegalEntity is { } legal)
        {
            Start("PartyLegalEntity");
            Text("RegistrationName", legal.RegistrationName);
            Identifier("CompanyID", legal.CompanyId, legal.CompanyIdSchemeId);
            End();
        }

        if (party.Contact is { } contact && (contact.Name ?? contact.Telephone ?? contact.Email) is not null)
        {
            Start("Contact");
            Text("Name", contact.Name);
            Text("Telephone", contact.Telephone);
            Text("ElectronicMail", contact.Email);
            End();
        }

        End();
    }

    private void WriteAddress(string elementName, DbnCoreInvoiceAddress address)
    {
        Start(elementName);
        Text("CityName", address.CityName);
        Text("PostalZone", address.PostalZone);
        Text("CountrySubentityCode", address.CountrySubentityCode);
        foreach (var line in address.Lines)
        {
            Start("AddressLine");
            Text("Line", line);
            End();
        }

        Start("Country");
        Text("IdentificationCode", address.CountryCode);
        End();
        End();
    }

    private void WriteAllowanceCharge(DbnCoreInvoiceAllowanceCharge allowanceCharge)
    {
        Start("AllowanceCharge");
        Text("ChargeIndicator", allowanceCharge.ChargeIndicator ? "true" : "false");
        Text("AllowanceChargeReasonCode", allowanceCharge.ReasonCode);
        Text("AllowanceChargeReason", allowanceCharge.Reason);
        Number("MultiplierFactorNumeric", allowanceCharge.MultiplierFactorNumeric);
        Amount("Amount", allowanceCharge.Amount);
        Amount("BaseAmount", allowanceCharge.BaseAmount);
        End();
    }

    private void WriteLine(DbnCoreInvoiceLine line)
    {
        Start("InvoiceLine");
        Text("ID", line.Id);
        Text("Note", line.Note);

        _writer.WriteStartElement("cbc", "InvoicedQuantity", Cbc);
        if (line.UnitCode is not null)
        {
            _writer.WriteAttributeString("unitCode", line.UnitCode);
        }

        _writer.WriteString(Format(line.Quantity));
        _writer.WriteEndElement();

        Amount("LineExtensionAmount", line.LineExtensionAmount);

        if (line.OrderLineId is not null)
        {
            Start("OrderLineReference");
            Text("LineID", line.OrderLineId);
            End();
        }

        foreach (var allowanceCharge in line.AllowanceCharges)
        {
            WriteAllowanceCharge(allowanceCharge);
        }

        Start("Item");
        Text("Description", line.Item.Description);
        Text("Name", line.Item.Name);
        ItemIdentification("BuyersItemIdentification", line.Item.BuyersItemId, null);
        ItemIdentification("SellersItemIdentification", line.Item.SellersItemId, null);
        ItemIdentification("StandardItemIdentification", line.Item.Gtin, "GTIN");
        End();

        Start("Price");
        Amount("PriceAmount", line.PriceAmount);
        Number("BaseQuantity", line.BaseQuantity);
        End();

        End();
    }

    private void ItemIdentification(string elementName, string? id, string? schemeId)
    {
        if (id is null)
        {
            return;
        }

        Start(elementName);
        Identifier("ID", id, schemeId);
        End();
    }

    private void Start(string name) => _writer.WriteStartElement("cac", name, Cac);

    private void End() => _writer.WriteEndElement();

    private void Text(string name, string? value)
    {
        if (value is not null)
        {
            _writer.WriteElementString("cbc", name, Cbc, value);
        }
    }

    private void Identifier(string name, string value, string? schemeId)
    {
        _writer.WriteStartElement("cbc", name, Cbc);
        if (schemeId is not null)
        {
            _writer.WriteAttributeString("schemeID", schemeId);
        }

        _writer.WriteString(value);
        _writer.WriteEndElement();
    }

    private void Date(string name, DateOnly? value) =>
        Text(name, value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private void Number(string name, decimal? value) => Text(name, value is { } number ? Format(number) : null);

    private void Amount(string name, decimal? value)
    {
        if (value is not { } amount)
        {
            return;
        }

        _writer.WriteStartElement("cbc", name, Cbc);
        _writer.WriteAttributeString("currencyID", _currency);
        _writer.WriteString(Format(amount));
        _writer.WriteEndElement();
    }

    /// <summary>Exact decimal text (xsd:decimal lexical form, never exponent notation); the supplied scale is kept.</summary>
    private static string Format(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
