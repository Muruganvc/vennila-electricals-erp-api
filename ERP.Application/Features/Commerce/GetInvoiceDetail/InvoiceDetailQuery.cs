namespace ERP.Application.Features.Commerce;

public sealed record InvoiceDetailQuery(long Id, bool Sales)
    : IRequest<OperationResult<InvoiceDetailRecord?>>;
