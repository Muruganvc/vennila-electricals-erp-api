using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using MediatR;

namespace ERP.Application.Features.Records;

public sealed record ListRecordsQuery<TEntity>(PageQuery Query)
    : IRequest<OperationResult<PageResult<Dictionary<string, object?>>>>
    where TEntity : Entity;

public sealed class ListRecordsHandler<TEntity>(IUnitOfWork unitOfWork)
    : IRequestHandler<ListRecordsQuery<TEntity>, OperationResult<PageResult<Dictionary<string, object?>>>>
    where TEntity : Entity
{
    public async Task<OperationResult<PageResult<Dictionary<string, object?>>>> Handle(
        ListRecordsQuery<TEntity> request,
        CancellationToken cancellationToken)
    {
        var query = unitOfWork.Repository<TEntity>().Query();
        query = RecordQuery.ApplySearch(query, request.Query.Search);
        query = RecordQuery.ApplyFilters(query, request.Query.Filters);
        var count = await query.CountAsync(cancellationToken);
        query = RecordQuery.ApplySorting(query, request.Query.SortBy, request.Query.SortDirection);
        var page = Math.Max(1, request.Query.Page);
        var pageSize = Math.Clamp(request.Query.PageSize, 1, 200);
        var entities = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var items = entities.Select(RecordMapper.ToRecord).ToArray();
        await RecordEnricher.EnrichAsync(unitOfWork, entities, items, cancellationToken);
        return OperationResult<PageResult<Dictionary<string, object?>>>.Success(
            new PageResult<Dictionary<string, object?>>(items, count, page, pageSize));
    }
}
