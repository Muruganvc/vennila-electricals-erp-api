namespace ERP.Application.Features.Inventory;

public sealed record StockTransferRequest(long ProductId, long FromLocationId, long ToLocationId, decimal Quantity, string? Note);
