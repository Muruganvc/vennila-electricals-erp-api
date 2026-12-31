namespace ERP.Application.Features.Commerce;

public sealed record StorefrontProduct(
    long Id,
    string ProductCode,
    string ProductName,
    string? BrandName,
    string? CompanyName,
    string? Description,
    decimal SellingPrice,
    decimal GstPercentage,
    bool IsAvailable,
    string? ImageUrl);
