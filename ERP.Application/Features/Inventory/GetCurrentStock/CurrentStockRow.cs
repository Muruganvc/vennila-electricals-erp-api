namespace ERP.Application.Features.Inventory;

internal sealed record CurrentStockRow(
    long Id,
    string ProductCode,
    string ProductName,
    string CategoryName,
    string UnitName,
    decimal CurrentStock,
    decimal MinimumStock,
    decimal? MaximumStock,
    decimal PurchasePrice);
