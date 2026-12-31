namespace ERP.Application.Features.Records;

public sealed record SaveRecordCommand<TEntity>(long? Id, JsonElement Body)
    : IRequest<OperationResult<RecordDto?>>
    where TEntity : Entity, new();
