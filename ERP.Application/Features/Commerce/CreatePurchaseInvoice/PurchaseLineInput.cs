namespace ERP.Application.Features.Commerce;

public sealed record PurchaseLineInput(long ProductId, decimal Quantity, decimal PurchaseRate, decimal DiscountPercentage, decimal GstPercentage);
