namespace ERP.Application.Features.Commerce;

public sealed record DocumentListQuery(PageQuery Page, string Kind)
    : IRequest<OperationResult<PageResult<DocumentRecord>>>;
