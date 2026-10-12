namespace Compass.Dbn.Documents.CoreInvoice.Models;

/// <summary>A document-level or line-level allowance (ChargeIndicator false) or charge (true).</summary>
public sealed record DbnCoreInvoiceAllowanceCharge(
    bool ChargeIndicator,
    string? ReasonCode,
    string? Reason,
    decimal? MultiplierFactorNumeric,
    decimal Amount,
    decimal? BaseAmount);
