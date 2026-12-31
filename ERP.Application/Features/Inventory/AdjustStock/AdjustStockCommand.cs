namespace ERP.Application.Features.Inventory;
public sealed record AdjustStockCommand(StockAdjustmentRequest Request) : IRequest<OperationResult<bool>>;
