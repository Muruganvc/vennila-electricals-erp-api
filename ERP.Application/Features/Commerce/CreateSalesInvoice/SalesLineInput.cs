namespace ERP.Application.Features.Commerce;

public sealed record SalesLineInput(long? ProductId, decimal Quantity, decimal SellingPrice, decimal DiscountPercentage, decimal GstPercentage, string? ProductName = null, string? QuantityUnit = null);
