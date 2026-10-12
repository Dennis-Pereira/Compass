namespace Compass.Dbn.Documents.CoreInvoice.Models;

/// <summary>PaymentMeans; the payee account fields are all present or all absent (account ID and branch are 1..1).</summary>
public sealed record DbnCoreInvoicePaymentMeans(
    string Code,
    string? PaymentId,
    string? PayeeAccountId,
    string? PayeeAccountName,
    string? FinancialInstitutionBranchId);
