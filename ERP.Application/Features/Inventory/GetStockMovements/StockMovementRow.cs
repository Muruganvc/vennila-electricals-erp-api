namespace ERP.Application.Features.Inventory;

internal sealed record StockMovementRow(
    long Id,
    long ProductId,
    string ProductName,
    string MovementType,
    decimal QuantityIn,
    decimal QuantityOut,
    decimal BalanceAfter,
    string Reference,
    DateTimeOffset OccurredAt,
    string? Note);
