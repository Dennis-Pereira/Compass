using System.Text.Json;
using Compass.Dbn.Discovery.Models;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// Input for building a Core Invoice. The invoice number, currency, total and both participant identifiers are the
/// authoritative values Compass already holds for the invoice; <paramref name="InvoiceData"/> supplies the rest of the
/// business content and can never override them.
/// </summary>
/// <param name="SenderIdentifier">The supplier's DBN participant identifier (cac:AccountingSupplierParty).</param>
/// <param name="ReceiverIdentifier">The customer's DBN participant identifier (cac:AccountingCustomerParty).</param>
public sealed record DbnCoreInvoiceBuildRequest(
    string InvoiceNumber,
    string Currency,
    decimal TotalAmount,
    DbnIdentifier SenderIdentifier,
    DbnIdentifier ReceiverIdentifier,
    JsonElement InvoiceData);
