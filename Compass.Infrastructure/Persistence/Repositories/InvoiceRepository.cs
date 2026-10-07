using Compass.Application.Abstractions.Persistence;
using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Compass.Infrastructure.Persistence.Repositories;

public sealed class InvoiceRepository(CompassDbContext context) : IInvoiceRepository
{
    public Task<bool> ExistsByExternalInvoiceIdAsync(Guid clientApplicationId, string externalInvoiceId, CancellationToken cancellationToken) =>
        context.Invoices.AnyAsync(
            x => x.ClientApplicationId == clientApplicationId && x.ExternalInvoiceId == externalInvoiceId,
            cancellationToken);

    public Task<Invoice?> GetByIdAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        context.Invoices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == invoiceId, cancellationToken);

    public void Add(Invoice invoice) => context.Invoices.Add(invoice);
}
