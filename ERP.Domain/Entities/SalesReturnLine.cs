namespace ERP.Domain.Entities;

public sealed class SalesReturnLine : CreatedEntity
{
    public long SalesReturnId { get; set; }
    public long? SalesInvoiceLineId { get; set; }
    public long ProductId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public string Reason { get; set; } = string.Empty;
}