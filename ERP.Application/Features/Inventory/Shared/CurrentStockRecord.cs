namespace ERP.Application.Features.Inventory;

public sealed record CurrentStockRecord(
    long ProductId,
    string ProductCode,
    string ProductName,
    string CategoryName,
    string UnitName,
    decimal CurrentStock,
    decimal MinimumStock,
    decimal? MaximumStock,
    decimal StockValue) : IStockRecord
{
    public IEnumerable<string?> SearchValues =>
    [
        ProductId.ToString(),
        ProductCode,
        ProductName,
        CategoryName,
        UnitName,
        CurrentStock.ToString(),
        MinimumStock.ToString(),
        MaximumStock?.ToString(),
        StockValue.ToString()
    ];

    /// <summary>Returns the formatted value for a supported current-stock field.</summary>
    public string? GetValue(string key) => key.ToLowerInvariant() switch
    {
        "productid" => ProductId.ToString(),
        "productcode" => ProductCode,
        "productname" => ProductName,
        "categoryname" => CategoryName,
        "unitname" => UnitName,
        "currentstock" => CurrentStock.ToString(),
        "minimumstock" => MinimumStock.ToString(),
        "maximumstock" => MaximumStock?.ToString(),
        "stockvalue" => StockValue.ToString(),
        _ => null
    };
}
