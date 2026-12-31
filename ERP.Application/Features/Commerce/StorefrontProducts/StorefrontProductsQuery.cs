namespace ERP.Application.Features.Commerce;

public sealed record StorefrontProductsQuery(PageQuery Page) : IRequest<OperationResult<PageResult<StorefrontProduct>>>;
