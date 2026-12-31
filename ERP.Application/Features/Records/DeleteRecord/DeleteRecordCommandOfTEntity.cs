namespace ERP.Application.Features.Records;

public sealed record DeleteRecordCommand<TEntity>(long Id) : IRequest<OperationResult<bool>>
    where TEntity : Entity;
