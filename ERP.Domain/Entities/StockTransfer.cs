namespace ERP.Domain.Entities;

public sealed class StockTransfer : VersionedEntity
{
    public string TransferNumber { get; set; } = string.Empty;
    public long FromLocationId { get; set; }
    public long ToLocationId { get; set; }
    public DateTimeOffset TransferDate { get; set; }
    public string Status { get; set; } = "Posted";
    public string? Note { get; set; }
}