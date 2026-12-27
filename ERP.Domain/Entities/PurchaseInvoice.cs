namespace ERP.Domain.Entities;

public sealed class PurchaseInvoice : VersionedEntity
{
    public string InvoiceNumber { get; set; } = string.Empty;
    public long SupplierId { get; set; }
    public string SupplierInvoiceNumber { get; set; } = string.Empty;
    public DateOnly InvoiceDate { get; set; }
    public string Status { get; set; } = "Posted";
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Notes { get; set; }
}