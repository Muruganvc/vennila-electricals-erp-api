namespace ERP.Application.Features.Commerce;

public sealed record CreateGuestOrderRequest(string CustomerName, string CustomerPhone, IReadOnlyList<GuestOrderLineInput> Lines);
