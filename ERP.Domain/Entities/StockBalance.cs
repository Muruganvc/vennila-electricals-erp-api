namespace ERP.Domain.Entities;

public sealed class StockBalance : IVersionedEntity
{
    public long ProductId { get; set; }
    public long StockLocationId { get; set; }
    public decimal Quantity { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long Version { get; set; } = 1;
    public long? CreatedBy { get; set; }
    public long? ModifiedBy { get; set; }
}