namespace ERP.Application.Features.Inventory;

public sealed record CurrentStockQuery(PageQuery Page, string? Alert, long? ProductId)
    : IRequest<OperationResult<PageResult<CurrentStockRecord>>>;
