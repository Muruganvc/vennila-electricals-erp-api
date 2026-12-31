namespace ERP.Application.Features.Commerce;

public sealed record GuestOrderLineRecord(long ProductId, string ProductName, decimal Quantity, decimal SellingPrice, decimal LineTotal);
