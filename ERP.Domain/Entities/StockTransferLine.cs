namespace ERP.Domain.Entities;

public sealed class StockTransferLine : CreatedEntity
{
    public long StockTransferId { get; set; }
    public int LineNumber { get; set; }
    public long ProductId { get; set; }
    public decimal Quantity { get; set; }
}