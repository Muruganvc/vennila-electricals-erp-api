namespace ERP.Application.Features.Commerce;

public sealed record ReviewGuestOrderCommand(long Id) : IRequest<OperationResult<bool>>;
