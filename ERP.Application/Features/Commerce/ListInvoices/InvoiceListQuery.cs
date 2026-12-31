namespace ERP.Application.Features.Commerce;

public sealed record InvoiceListQuery(PageQuery Page, bool Sales)
    : IRequest<OperationResult<PageResult<InvoiceListRecord>>>;
