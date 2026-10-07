using Compass.Application.Invoices.Models;
using MediatR;

namespace Compass.Application.Invoices.Queries;

public sealed record GetInvoiceQuery(Guid InvoiceId) : IRequest<InvoiceDto>;
