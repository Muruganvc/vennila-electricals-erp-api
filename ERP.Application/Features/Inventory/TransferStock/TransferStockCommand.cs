namespace ERP.Application.Features.Inventory;
public sealed record TransferStockCommand(StockTransferRequest Request) : IRequest<OperationResult<bool>>;
