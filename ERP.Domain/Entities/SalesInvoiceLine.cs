namespace ERP.Domain.Entities;

public sealed class SalesInvoiceLine : CreatedEntity
{
    public long SalesInvoiceId { get; set; }
    public int LineNumber { get; set; }
    public long? ProductId { get; set; }
    public string ProductCodeSnapshot { get; set; } = string.Empty;
    public string ProductNameSnapshot { get; set; } = string.Empty;
    public string? QuantityUnitSnapshot { get; set; }
    public string? HsnCodeSnapshot { get; set; }
    public decimal Quantity { get; set; }
    public decimal SellingPrice { get; set; }
    public decimal DiscountPercentage { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal GstPercentage { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
}