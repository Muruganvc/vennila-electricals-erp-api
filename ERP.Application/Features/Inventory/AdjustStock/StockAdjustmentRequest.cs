namespace ERP.Application.Features.Inventory;

public sealed record StockAdjustmentRequest(long ProductId, decimal QuantityDelta, string Reason);
