namespace ERP.Application.Features.Records;

public sealed record GetRecordQuery<TEntity>(long Id)
    : IRequest<OperationResult<RecordDto?>>
    where TEntity : Entity;
