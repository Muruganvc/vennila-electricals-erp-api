namespace ERP.Domain.Entities;

public sealed class Product : AuditedEntity
{
    private string? _barcode;

    public string ProductCode { get; set; } = string.Empty;
    public string? Barcode
    {
        get => _barcode;
        set => _barcode = string.IsNullOrWhiteSpace(value) ? null : value;
    }
    public string ProductName { get; set; } = string.Empty;
    public long CategoryId { get; set; }
    public long? SubcategoryId { get; set; }
    public long? BrandId { get; set; }
    public long UnitId { get; set; }
    public long? TaxRateId { get; set; }
    public string? HsnCode { get; set; }
    public decimal GstPercentage { get; set; }
    public decimal Mrp { get; set; }
    public decimal PurchasePrice { get; set; }
    public decimal SellingPrice { get; set; }
    public decimal? WholesalePrice { get; set; }
    public decimal OpeningStock { get; set; }
    public decimal MinimumStock { get; set; }
    public decimal? MaximumStock { get; set; }
    public string? Description { get; set; }
    public string? RackLocation { get; set; }
    public bool IsActive { get; set; } = true;
}