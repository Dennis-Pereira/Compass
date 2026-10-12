namespace Compass.Dbn.Documents.CoreInvoice.Models;

public sealed record DbnCoreInvoiceDelivery(DateOnly? ActualDeliveryDate, DbnCoreInvoiceAddress? Address);
