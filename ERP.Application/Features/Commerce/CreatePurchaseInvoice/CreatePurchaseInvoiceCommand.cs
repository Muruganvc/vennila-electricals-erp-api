namespace ERP.Application.Features.Commerce;

public sealed record CreatePurchaseInvoiceCommand(CreatePurchaseInvoiceRequest Request)
    : IRequest<OperationResult<PurchaseInvoiceCreatedRecord>>;
