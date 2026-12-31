namespace ERP.Application.Features.Commerce;

public sealed record CreateSalesReturnCommand(SalesReturnRequest Request) : IRequest<OperationResult<bool>>;
