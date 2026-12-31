namespace ERP.Application.Features.Commerce;

public sealed record CreatePurchaseReturnCommand(PurchaseReturnRequest Request) : IRequest<OperationResult<bool>>;
