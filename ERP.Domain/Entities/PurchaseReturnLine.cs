namespace ERP.Domain.Entities;

public sealed class PurchaseReturnLine : CreatedEntity
{
    public long PurchaseReturnId { get; set; }
    public long? PurchaseInvoiceLineId { get; set; }
    public long ProductId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public string Reason { get; set; } = string.Empty;
}