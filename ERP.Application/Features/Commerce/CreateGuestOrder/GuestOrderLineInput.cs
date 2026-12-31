namespace ERP.Application.Features.Commerce;

public sealed record GuestOrderLineInput(long ProductId, decimal Quantity);
