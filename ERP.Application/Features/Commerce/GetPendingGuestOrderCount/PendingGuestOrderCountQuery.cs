namespace ERP.Application.Features.Commerce;

public sealed record PendingGuestOrderCountQuery : IRequest<OperationResult<int>>;
