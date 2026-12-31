namespace ERP.Application.Features.Commerce;

public sealed record GuestOrderReceipt(long Id, string OrderNumber, decimal TotalAmount);
