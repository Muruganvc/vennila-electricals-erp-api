namespace ERP.Application.Features.Records;

public sealed record ListRecordsQuery<TEntity>(PageQuery Query)
    : IRequest<OperationResult<PageResult<RecordDto>>>
    where TEntity : Entity;
