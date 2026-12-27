namespace ERP.Domain.Entities;

public sealed class StockMovement : ActorEntity
{
    public long ProductId { get; set; }
    public long StockLocationId { get; set; }
    public string MovementType { get; set; } = string.Empty;
    public decimal QuantityIn { get; set; }
    public decimal QuantityOut { get; set; }
    public decimal BalanceAfter { get; set; }
    public string? ReferenceType { get; set; }
    public long? ReferenceId { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}