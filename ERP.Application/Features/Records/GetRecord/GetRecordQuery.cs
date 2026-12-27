using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using MediatR;

namespace ERP.Application.Features.Records;

public sealed record GetRecordQuery<TEntity>(long Id)
    : IRequest<Dictionary<string, object?>?>
    where TEntity : Entity;

public sealed class GetRecordHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<GetRecordQuery<TEntity>, Dictionary<string, object?>?>
    where TEntity : Entity
{
    public async Task<Dictionary<string, object?>?> Handle(
        GetRecordQuery<TEntity> request,
        CancellationToken cancellationToken)
    {
        var entity = await unitOfWork.Repository<TEntity>().FindAsync(cancellationToken, request.Id);
        if (entity is null)
            return null;
        var records = new[] { RecordMapper.ToRecord(entity) };
        await RecordEnricher.EnrichAsync(unitOfWork, [entity], records, cancellationToken);
        return records[0];
    }
}
