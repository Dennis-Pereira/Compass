using Compass.Dbn.Documents.CoreInvoice.Models;

namespace Compass.Dbn.Documents.CoreInvoice;

/// <summary>
/// LegalMonetaryTotal derived from the invoice content (Core Invoice Profile v1.1 §4.2 definitions): line extension is
/// the sum of line net amounts; allowance/charge totals are the sums of document-level allowances/charges; tax exclusive
/// = line extension − allowances + charges; tax inclusive = tax exclusive + tax; payable = tax inclusive. Totals are
/// always computed, never taken from invoiceData. Allowance/charge totals are null when there is nothing to total.
/// </summary>
internal sealed record DbnCoreInvoiceTotals(
    decimal LineExtensionAmount,
    decimal? AllowanceTotalAmount,
    decimal? ChargeTotalAmount,
    decimal TaxExclusiveAmount,
    decimal TaxInclusiveAmount,
    decimal PayableAmount)
{
    public static DbnCoreInvoiceTotals Calculate(DbnCoreInvoiceData data)
    {
        var lineExtension = data.Lines.Sum(l => l.LineExtensionAmount);
        var allowances = data.AllowanceCharges.Where(a => !a.ChargeIndicator).ToList();
        var charges = data.AllowanceCharges.Where(a => a.ChargeIndicator).ToList();
        decimal? allowanceTotal = allowances.Count > 0 ? allowances.Sum(a => a.Amount) : null;
        decimal? chargeTotal = charges.Count > 0 ? charges.Sum(a => a.Amount) : null;

        var taxExclusive = lineExtension - (allowanceTotal ?? 0m) + (chargeTotal ?? 0m);
        var taxInclusive = taxExclusive + (data.Tax?.TaxAmount ?? 0m);

        return new DbnCoreInvoiceTotals(lineExtension, allowanceTotal, chargeTotal, taxExclusive, taxInclusive, taxInclusive);
    }
}
