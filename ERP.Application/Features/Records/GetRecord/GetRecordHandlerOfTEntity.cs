namespace ERP.Application.Features.Records;

public sealed class GetRecordHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<GetRecordQuery<TEntity>, OperationResult<RecordDto?>>
    where TEntity : Entity
{
    /// <summary>Loads an entity by identifier and maps it to its API record.</summary>
    public async Task<OperationResult<RecordDto?>> Handle(
        GetRecordQuery<TEntity> request,
        CancellationToken cancellationToken)
    {
        var entity = await unitOfWork.Repository<TEntity>().FindAsync(cancellationToken, request.Id);
        if (entity is null)
            return OperationResult<RecordDto?>.Success(null);
        RecordDto[] records = [RecordMapper.ToRecord(entity)];
        await RecordEnricher.EnrichAsync(unitOfWork, [entity], records, cancellationToken);
        return OperationResult<RecordDto?>.Success(records[0]);
    }
}
