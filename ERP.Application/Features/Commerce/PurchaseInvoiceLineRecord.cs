namespace ERP.Application.Features.Commerce;

public sealed record PurchaseInvoiceLineRecord(
    long ProductId,
    string ProductName,
    long? BrandId,
    string? BrandName,
    string? CompanyName,
    decimal Quantity,
    decimal Rate,
    decimal DiscountPercentage,
    decimal GstPercentage);
