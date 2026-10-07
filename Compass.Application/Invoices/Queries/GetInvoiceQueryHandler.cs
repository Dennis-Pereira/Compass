using Compass.Application.Abstractions.Persistence;
using Compass.Application.Exceptions;
using Compass.Application.Invoices.Models;
using MediatR;

namespace Compass.Application.Invoices.Queries;

public sealed class GetInvoiceQueryHandler(IInvoiceRepository invoices) : IRequestHandler<GetInvoiceQuery, InvoiceDto>
{
    public async Task<InvoiceDto> Handle(GetInvoiceQuery query, CancellationToken cancellationToken)
    {
        var invoice = await invoices.GetByIdAsync(query.InvoiceId, cancellationToken)
            ?? throw new NotFoundException("Invoice was not found.");

        return InvoiceDto.From(invoice);
    }
}
