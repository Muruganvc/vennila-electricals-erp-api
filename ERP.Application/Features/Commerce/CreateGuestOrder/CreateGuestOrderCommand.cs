namespace ERP.Application.Features.Commerce;

public sealed record CreateGuestOrderCommand(CreateGuestOrderRequest Request) : IRequest<OperationResult<GuestOrderReceipt>>;
