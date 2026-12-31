namespace ERP.Application.Features.Inventory;

public sealed record StockMovementsQuery(PageQuery Page, long? ProductId)
    : IRequest<OperationResult<PageResult<StockMovementRecord>>>;
