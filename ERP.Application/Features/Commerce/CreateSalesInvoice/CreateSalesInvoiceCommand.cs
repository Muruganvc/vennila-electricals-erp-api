namespace ERP.Application.Features.Commerce;

public sealed record CreateSalesInvoiceCommand(CreateSalesInvoiceRequest Request)
    : IRequest<OperationResult<SalesInvoiceCreatedRecord>>;
