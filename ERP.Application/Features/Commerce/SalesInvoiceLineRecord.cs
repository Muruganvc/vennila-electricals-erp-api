namespace ERP.Application.Features.Commerce;

public sealed record SalesInvoiceLineRecord(
    long? ProductId,
    string ProductName,
    string? QuantityUnit,
    long? BrandId,
    string? BrandName,
    string? CompanyName,
    decimal Quantity,
    decimal Rate,
    decimal SellingPrice,
    decimal DiscountPercentage,
    decimal GstPercentage,
    decimal TaxAmount);
