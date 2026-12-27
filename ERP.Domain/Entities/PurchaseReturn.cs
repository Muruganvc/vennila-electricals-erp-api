namespace ERP.Domain.Entities;

public sealed class PurchaseReturn : CreatedEntity
{
    public string ReturnNumber { get; set; } = string.Empty;
    public long PurchaseInvoiceId { get; set; }
    public DateOnly ReturnDate { get; set; }
    public string? Reason { get; set; }
    public decimal TotalAmount { get; set; }
}