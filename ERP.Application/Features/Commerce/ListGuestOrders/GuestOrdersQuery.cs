namespace ERP.Application.Features.Commerce;

public sealed record GuestOrdersQuery(PageQuery Page) : IRequest<OperationResult<PageResult<GuestOrderRecord>>>;
