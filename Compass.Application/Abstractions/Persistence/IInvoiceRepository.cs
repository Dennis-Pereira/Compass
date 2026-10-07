using Compass.Domain.Entities;

namespace Compass.Application.Abstractions.Persistence;

public interface IInvoiceRepository
{
    Task<bool> ExistsByExternalInvoiceIdAsync(Guid clientApplicationId, string externalInvoiceId, CancellationToken cancellationToken);

    Task<Invoice?> GetByIdAsync(Guid invoiceId, CancellationToken cancellationToken);

    void Add(Invoice invoice);
}
