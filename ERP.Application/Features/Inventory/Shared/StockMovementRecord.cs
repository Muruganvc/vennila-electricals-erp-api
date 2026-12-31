namespace ERP.Application.Features.Inventory;

public sealed record StockMovementRecord(
    long Id,
    long ProductId,
    string ProductName,
    string MovementType,
    decimal QuantityIn,
    decimal QuantityOut,
    decimal BalanceAfter,
    string Reference,
    DateTimeOffset OccurredAt,
    string? Note) : IStockRecord
{
    public IEnumerable<string?> SearchValues =>
    [
        Id.ToString(),
        ProductId.ToString(),
        ProductName,
        MovementType,
        QuantityIn.ToString(),
        QuantityOut.ToString(),
        BalanceAfter.ToString(),
        Reference,
        OccurredAt.ToString(),
        Note
    ];

    /// <summary>Returns the formatted value for a supported stock-movement field.</summary>
    public string? GetValue(string key) => key.ToLowerInvariant() switch
    {
        "id" => Id.ToString(),
        "productid" => ProductId.ToString(),
        "productname" => ProductName,
        "movementtype" => MovementType,
        "quantityin" => QuantityIn.ToString(),
        "quantityout" => QuantityOut.ToString(),
        "balanceafter" => BalanceAfter.ToString(),
        "reference" => Reference,
        "occurredat" => OccurredAt.ToString(),
        "note" => Note,
        _ => null
    };
}
