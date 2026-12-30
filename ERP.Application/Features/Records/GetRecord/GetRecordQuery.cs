using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using MediatR;

namespace ERP.Application.Features.Records;

public sealed record GetRecordQuery<TEntity>(long Id)
    : IRequest<OperationResult<Dictionary<string, object?>?>>
    where TEntity : Entity;

public sealed class GetRecordHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<GetRecordQuery<TEntity>, OperationResult<Dictionary<string, object?>?>>
    where TEntity : Entity
{
    public async Task<OperationResult<Dictionary<string, object?>?>> Handle(
        GetRecordQuery<TEntity> request,
        CancellationToken cancellationToken)
    {
        var entity = await unitOfWork.Repository<TEntity>().FindAsync(cancellationToken, request.Id);
        if (entity is null)
            return OperationResult<Dictionary<string, object?>?>.Success(null);
        var records = new[] { RecordMapper.ToRecord(entity) };
        await RecordEnricher.EnrichAsync(unitOfWork, [entity], records, cancellationToken);
        return OperationResult<Dictionary<string, object?>?>.Success(records[0]);
    }
}
